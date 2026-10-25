using System.Collections.Concurrent;
using AutoCore;
using AutoPackages.Abstractions.Context;

namespace AutoSerialization.Secrets;

/// <summary>
/// Runtime secret store implementing <see cref="IServiceSecrets"/>.
/// Resolves declared secrets through registered providers, caches resolved secrets in-memory
/// for the run lifecycle, registers values with <see cref="ISecretMasker"/>, and tracks structured diagnostics.
/// Secret values are never persisted to disk, manifests, logs, or reports.
/// </summary>
public sealed class AutomationSecretStore : IServiceSecrets
{
    private readonly Dictionary<string, AutomationSecretDeclaration> _declarations;
    private readonly ISecretProviderRegistry _providerRegistry;
    private readonly ISecretMasker _masker;
    private readonly IServiceLogger? _logger;
    private readonly bool _allowUndeclaredSecrets;
    private readonly ConcurrentDictionary<string, string> _resolvedCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PackageDiagnostic> _diagnostics = [];
    private readonly object _diagLock = new();

    /// <summary>
    /// Gets all declared secrets managed by this store.
    /// </summary>
    public IReadOnlyDictionary<string, AutomationSecretDeclaration> Declarations => _declarations;

    /// <summary>
    /// Gets the masker service associated with this store.
    /// </summary>
    public ISecretMasker Masker => _masker;

    /// <summary>
    /// Gets the structured diagnostics produced during secret resolution.
    /// </summary>
    public IReadOnlyList<PackageDiagnostic> Diagnostics
    {
        get
        {
            lock (_diagLock)
            {
                return _diagnostics.ToArray();
            }
        }
    }

    public AutomationSecretStore(
        IEnumerable<AutomationSecretDeclaration>? declarations,
        ISecretProviderRegistry providerRegistry,
        ISecretMasker? masker = null,
        IServiceLogger? logger = null,
        bool allowUndeclaredSecrets = false)
    {
        _providerRegistry = providerRegistry ?? throw new ArgumentNullException(nameof(providerRegistry));
        _masker = masker ?? new SecretMasker();
        // Logging boundary: every message emitted by the store is redacted with the store's masker,
        // regardless of whether the caller wrapped the logger.
        _logger = logger == null ? null : MaskingServiceLogger.Wrap(logger, _masker);
        _allowUndeclaredSecrets = allowUndeclaredSecrets;

        _declarations = new Dictionary<string, AutomationSecretDeclaration>(StringComparer.OrdinalIgnoreCase);
        if (declarations != null)
        {
            foreach (var decl in declarations)
            {
                if (!string.IsNullOrWhiteSpace(decl.Name))
                {
                    _declarations[decl.Name.Trim()] = decl;
                }
            }
        }
    }

    /// <summary>
    /// Resolves the runtime value of a declared secret by name.
    /// </summary>
    /// <param name="secretName">The declared secret name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved secret value, or <c>null</c> if not configured or unresolvable.</returns>
    public async Task<string?> ResolveSecretAsync(string secretName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(secretName))
        {
            AddDiagnostic(new PackageDiagnostic(
                SecretDiagnosticCodes.InvalidSecretReference,
                "Secret name cannot be null or empty.",
                DiagnosticSeverity.Error,
                secretName));
            return null;
        }

        string trimmedName = secretName.Trim();

        // 1. Check in-memory cache
        if (_resolvedCache.TryGetValue(trimmedName, out var cachedValue))
        {
            return cachedValue;
        }

        // 2. Locate declaration
        if (!_declarations.TryGetValue(trimmedName, out var declaration))
        {
            if (!_allowUndeclaredSecrets)
            {
                AddDiagnostic(new PackageDiagnostic(
                    SecretDiagnosticCodes.SecretNotFound,
                    $"Secret '{trimmedName}' is not declared in the automation manifest.",
                    DiagnosticSeverity.Error,
                    trimmedName));
                _logger?.LogWarning($"Attempted to resolve undeclared secret '{trimmedName}'.");
                return null;
            }

            declaration = new AutomationSecretDeclaration
            {
                Name = trimmedName,
                Required = false
            };
        }

        // 3. Parse reference
        SecretReference reference;
        try
        {
            reference = SecretReference.FromDeclaration(declaration);
        }
        catch (Exception ex)
        {
            // Never propagate raw exception text: it may echo declaration content.
            AddDiagnostic(new PackageDiagnostic(
                SecretDiagnosticCodes.InvalidSecretReference,
                $"Secret reference for '{trimmedName}' is malformed ({ex.GetType().Name}).",
                DiagnosticSeverity.Error,
                trimmedName));
            return null;
        }

        // 4. Resolve provider
        var provider = _providerRegistry.GetProvider(reference.ProviderHint);
        if (provider == null)
        {
            string providerDesc = reference.ProviderHint ?? "default";
            var diag = new PackageDiagnostic(
                SecretDiagnosticCodes.SecretProviderNotFound,
                $"No secret provider registered for provider '{providerDesc}' to resolve secret '{trimmedName}'.",
                declaration.Required ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                trimmedName);
            AddDiagnostic(diag);

            if (declaration.Required)
            {
                AddDiagnostic(new PackageDiagnostic(
                    SecretDiagnosticCodes.RequiredSecretMissing,
                    $"Required secret '{trimmedName}' could not be resolved because provider '{providerDesc}' is not registered.",
                    DiagnosticSeverity.Error,
                    trimmedName));
                _logger?.LogError($"Required secret '{trimmedName}' missing: provider '{providerDesc}' not registered.");
            }
            else
            {
                _logger?.LogInfo($"Optional secret '{trimmedName}' skipped: provider '{providerDesc}' not registered.");
            }

            return null;
        }

        // 5. Execute resolution
        var request = new SecretResolutionRequest
        {
            Reference = reference
        };

        _logger?.LogDebug($"Resolving secret '{trimmedName}' using provider '{provider.ProviderName}'...");

        SecretResolutionResult? result;
        try
        {
            result = await provider.ResolveSecretAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Preserve cancellation semantics, but never propagate the provider's exception object:
            // its message is provider-controlled and could contain sensitive content.
            cancellationToken.ThrowIfCancellationRequested();
            throw new OperationCanceledException(
                $"Resolution of secret '{trimmedName}' was cancelled by provider '{provider.ProviderName}'.");
        }
        catch (Exception ex)
        {
            // Provider exception messages are untrusted: they may contain resolved secret values,
            // authentication tokens, request/response content, or credentials. Only the stable
            // provider name and the exception category (CLR type name) are reported.
            string failureCategory = ex.GetType().Name;
            AddDiagnostic(new PackageDiagnostic(
                SecretDiagnosticCodes.SecretResolutionFailed,
                $"Secret '{trimmedName}' could not be resolved: provider '{provider.ProviderName}' failed with an unexpected error ({failureCategory}).",
                declaration.Required ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                trimmedName));

            if (declaration.Required)
            {
                AddDiagnostic(new PackageDiagnostic(
                    SecretDiagnosticCodes.RequiredSecretMissing,
                    $"Required secret '{trimmedName}' could not be resolved due to provider error.",
                    DiagnosticSeverity.Error,
                    trimmedName));
                _logger?.LogError($"Failed to resolve required secret '{trimmedName}' from '{provider.ProviderName}' ({failureCategory}).");
            }
            else
            {
                _logger?.LogWarning($"Failed to resolve optional secret '{trimmedName}' from '{provider.ProviderName}' ({failureCategory}).");
            }

            return null;
        }

        if (result == null)
        {
            AddDiagnostic(new PackageDiagnostic(
                SecretDiagnosticCodes.SecretResolutionFailed,
                $"Secret '{trimmedName}' could not be resolved: provider '{provider.ProviderName}' returned no result.",
                declaration.Required ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                trimmedName));

            if (declaration.Required)
            {
                AddDiagnostic(new PackageDiagnostic(
                    SecretDiagnosticCodes.RequiredSecretMissing,
                    $"Required secret '{trimmedName}' could not be resolved due to provider error.",
                    DiagnosticSeverity.Error,
                    trimmedName));
            }

            return null;
        }

        // 6. Handle result
        if (result.IsSuccess && result.Value != null)
        {
            string secretValue = result.Value;
            _masker.RegisterSecret(secretValue);
            _resolvedCache[trimmedName] = secretValue;
            _logger?.LogInfo($"Successfully resolved secret '{trimmedName}' from '{provider.ProviderName}'.");
            return secretValue;
        }

        // Record provider diagnostic. Provider messages are redacted with the masker as
        // defense-in-depth so previously resolved secrets cannot be echoed through diagnostics.
        if (result.Diagnostic != null)
        {
            AddDiagnostic(result.Diagnostic with { Message = _masker.Mask(result.Diagnostic.Message) });
        }

        if (declaration.Required)
        {
            AddDiagnostic(new PackageDiagnostic(
                SecretDiagnosticCodes.RequiredSecretMissing,
                $"Required secret '{trimmedName}' was not resolved (status: {result.Status}).",
                DiagnosticSeverity.Error,
                trimmedName));
            _logger?.LogError($"Required secret '{trimmedName}' resolution failed with status '{result.Status}'.");
        }
        else
        {
            _logger?.LogInfo($"Optional secret '{trimmedName}' was not resolved (status: {result.Status}).");
        }

        return null;
    }

    /// <summary>
    /// Checks whether a secret is already resolved in memory.
    /// </summary>
    public bool IsResolved(string secretName)
    {
        return !string.IsNullOrWhiteSpace(secretName) && _resolvedCache.ContainsKey(secretName.Trim());
    }

    /// <summary>
    /// Clears the runtime in-memory secret cache.
    /// </summary>
    public void ClearCache()
    {
        _resolvedCache.Clear();
    }

    private void AddDiagnostic(PackageDiagnostic diagnostic)
    {
        lock (_diagLock)
        {
            _diagnostics.Add(diagnostic);
        }
    }
}
