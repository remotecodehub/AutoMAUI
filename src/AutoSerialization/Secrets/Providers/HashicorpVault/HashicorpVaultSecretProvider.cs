using System.Net;
using System.Text.Json;
using AutoSerialization.Secrets;
using VaultSharp;
using VaultSharp.Core;
using VaultSharp.V1.AuthMethods;
using VaultSharp.V1.AuthMethods.Token;

namespace AutoSerialization.Secrets.Providers.HashicorpVault;

/// <summary>
/// Concrete secret provider adapter for HashiCorp Vault (Issue #5).
/// Connects to Vault (Vault 2.2 / hashicorp/vault:latest) using the official VaultSharp .NET SDK,
/// resolving secrets from KV v2 or KV v1 secret engines.
/// Keeps all Vault SDK types and communication mechanics encapsulated behind <see cref="ISecretProvider"/>.
/// </summary>
public sealed class HashicorpVaultSecretProvider : ISecretProvider, IDisposable
{
    private const string ProviderIdentifier = "vault";
    private readonly HashicorpVaultConfiguration _config;
    private readonly IVaultClient _vaultClient;
    private readonly HttpClient? _injectedHttpClient;
    private readonly bool _ownsHttpClient;

    public string ProviderName => ProviderIdentifier;

    public HashicorpVaultConfiguration Configuration => _config;

    public HashicorpVaultSecretProvider(HashicorpVaultConfiguration config)
        : this(config, CreateDefaultVaultClient(config))
    {
    }

    internal HashicorpVaultSecretProvider(HashicorpVaultConfiguration config, IVaultClient vaultClient)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _vaultClient = vaultClient ?? throw new ArgumentNullException(nameof(vaultClient));
    }

    internal HashicorpVaultSecretProvider(HashicorpVaultConfiguration config, HttpClient httpClient, bool ownsHttpClient = false)
        : this(config, CreateVaultClientFromHttpClient(config, httpClient))
    {
        _injectedHttpClient = httpClient;
        _ownsHttpClient = ownsHttpClient;
    }

    public async Task<SecretResolutionResult> ResolveSecretAsync(
        SecretResolutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reference = request.Reference;

        // 1. Validate configuration
        if (string.IsNullOrWhiteSpace(_config.Token))
        {
            return SecretResolutionResult.ConfigurationInvalid(
                reference,
                ProviderName,
                $"Vault authentication token is not configured for provider '{ProviderName}'.");
        }

        if (string.IsNullOrWhiteSpace(reference.Path))
        {
            return SecretResolutionResult.InvalidReference(
                reference,
                ProviderName,
                $"Secret reference for '{reference.LogicalName}' does not specify a valid Vault path.");
        }

        // 2. Normalize path
        string normalizedPath = NormalizePath(reference.Path, _config.MountPath);
        string? targetKey = reference.Key;

        try
        {
            return await QueryVaultAsync(reference, normalizedPath, targetKey, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (VaultApiException ex)
        {
            return MapVaultApiExceptionToResult(ex, reference, normalizedPath);
        }
        catch (HttpRequestException ex)
        {
            return SecretResolutionResult.ProviderUnavailable(
                reference,
                ProviderName,
                $"HashiCorp Vault provider is unreachable at '{_config.GetRedactedServerUrl()}': {ex.HttpRequestError}.");
        }
        catch (Exception ex) when (ex is TimeoutException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return SecretResolutionResult.ProviderUnavailable(
                reference,
                ProviderName,
                $"HashiCorp Vault provider timed out after {_config.Timeout.TotalSeconds} seconds at '{_config.GetRedactedServerUrl()}'.");
        }
        catch (Exception ex)
        {
            return SecretResolutionResult.ProviderError(
                reference,
                ProviderName,
                $"Unexpected error communicating with HashiCorp Vault: {ex.GetType().Name}.");
        }
    }

    private async Task<SecretResolutionResult> QueryVaultAsync(
        SecretReference reference,
        string normalizedPath,
        string? targetKey,
        CancellationToken cancellationToken)
    {
        IDictionary<string, object>? rawData = null;
        try
        {
            rawData = await FetchSecretDataAsync(normalizedPath, cancellationToken).ConfigureAwait(false);
        }
        catch (VaultApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound || ex.StatusCode == 404)
        {
            // If direct path returned 404 and path has multiple segments and no explicit key was given,
            // try parent path with the last segment as key (e.g. "erp/api-key" -> path "erp", key "api-key")
            if (string.IsNullOrEmpty(targetKey) && normalizedPath.Contains('/'))
            {
                int lastSlash = normalizedPath.LastIndexOf('/');
                string parentPath = normalizedPath[..lastSlash];
                string inferredKey = normalizedPath[(lastSlash + 1)..];

                try
                {
                    var parentData = await FetchSecretDataAsync(parentPath, cancellationToken).ConfigureAwait(false);
                    if (parentData != null)
                    {
                        return ExtractValueFromData(reference, parentPath, inferredKey, parentData);
                    }
                }
                catch (Exception)
                {
                    // Fall through to returning the original 404
                }
            }

            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret '{reference.LogicalName}' not found in Vault at path '{normalizedPath}'.");
        }

        if (rawData != null)
        {
            return ExtractValueFromData(reference, normalizedPath, targetKey, rawData);
        }

        return SecretResolutionResult.ProviderError(
            reference,
            ProviderName,
            $"Malformed KV response structure from Vault at '{normalizedPath}'.");
    }

    private async Task<IDictionary<string, object>?> FetchSecretDataAsync(
        string path,
        CancellationToken cancellationToken)
    {
        if (_config.EngineVersion == VaultEngineVersion.V2)
        {
            var secret = await _vaultClient.V1.Secrets.KeyValue.V2.ReadSecretAsync(
                path: path,
                version: null,
                mountPoint: _config.MountPath
            ).WaitAsync(cancellationToken).ConfigureAwait(false);

            return secret?.Data?.Data;
        }
        else
        {
            var secret = await _vaultClient.V1.Secrets.KeyValue.V1.ReadSecretAsync(
                path: path,
                mountPoint: _config.MountPath
            ).WaitAsync(cancellationToken).ConfigureAwait(false);

            return secret?.Data;
        }
    }

    private SecretResolutionResult ExtractValueFromData(
        SecretReference reference,
        string path,
        string? targetKey,
        IDictionary<string, object> rawData)
    {
        if (rawData.Count == 0)
        {
            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret at path '{path}' exists but contains no data entries.");
        }

        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in rawData)
        {
            data[kvp.Key] = ConvertValueToString(kvp.Value);
        }

        // 1. Explicit key specified
        if (!string.IsNullOrWhiteSpace(targetKey))
        {
            if (data.TryGetValue(targetKey, out var val))
            {
                return SecretResolutionResult.Success(reference, val);
            }

            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret at path '{path}' was found, but key '{targetKey}' does not exist in secret payload.");
        }

        // 2. Single entry in data: automatically return that value
        if (data.Count == 1)
        {
            return SecretResolutionResult.Success(reference, data.Values.First());
        }

        // 3. Check for standard convention keys: "value" or matching the logical name
        if (data.TryGetValue("value", out var valueVal))
        {
            return SecretResolutionResult.Success(reference, valueVal);
        }

        if (data.TryGetValue(reference.LogicalName, out var namedVal))
        {
            return SecretResolutionResult.Success(reference, namedVal);
        }

        // 4. Ambiguous multiple keys without key specification
        string availableKeys = string.Join(", ", data.Keys.Select(k => $"'{k}'"));
        return SecretResolutionResult.InvalidReference(
            reference,
            ProviderName,
            $"Secret at path '{path}' contains multiple keys ({availableKeys}). Reference must specify the target key using '#key' or 'path/key'.");
    }

    private static string ConvertValueToString(object? val)
    {
        if (val is null) return string.Empty;
        if (val is string s) return s;
        if (val is JsonElement je)
        {
            return je.ValueKind == JsonValueKind.String ? je.GetString() ?? string.Empty : je.GetRawText();
        }
        return val.ToString() ?? string.Empty;
    }

    private SecretResolutionResult MapVaultApiExceptionToResult(
        VaultApiException ex,
        SecretReference reference,
        string path)
    {
        if (ex.HttpStatusCode == HttpStatusCode.NotFound || ex.StatusCode == 404)
        {
            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret '{reference.LogicalName}' not found in Vault at path '{path}'.");
        }

        if (ex.HttpStatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized || ex.StatusCode is 403 or 401)
        {
            return SecretResolutionResult.AuthenticationFailed(
                reference,
                ProviderName,
                $"Authentication or authorization failed for HashiCorp Vault at '{_config.GetRedactedServerUrl()}'.");
        }

        return SecretResolutionResult.ProviderError(
            reference,
            ProviderName,
            $"HashiCorp Vault returned HTTP {ex.StatusCode} for secret '{reference.LogicalName}'.");
    }

    private static string NormalizePath(string declaredPath, string mountPath)
    {
        string trimmed = declaredPath.Trim().TrimStart('/');

        // If declared path explicitly starts with the mount, strip it to prevent /v1/secret/data/secret/...
        string mountPrefix = mountPath.Trim('/') + "/";
        if (trimmed.StartsWith(mountPrefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[mountPrefix.Length..];
        }

        // Also check if user passed "data/..." in KV v2
        if (trimmed.StartsWith("data/", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[5..];
        }

        return trimmed.TrimStart('/');
    }

    private static IVaultClient CreateDefaultVaultClient(HashicorpVaultConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var token = string.IsNullOrWhiteSpace(config.Token) ? "unconfigured" : config.Token;
        IAuthMethodInfo authMethod = new TokenAuthMethodInfo(token);
        var settings = new VaultClientSettings(config.ServerUrl.AbsoluteUri, authMethod)
        {
            VaultServiceTimeout = config.Timeout,
            Namespace = config.Namespace
        };

        if (config.SkipTlsVerification)
        {
            settings.PostProcessHttpClientHandlerAction = handler =>
            {
                if (handler is HttpClientHandler clientHandler)
                {
                    clientHandler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
                }
                else if (handler is SocketsHttpHandler socketsHandler)
                {
                    socketsHandler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
                }
            };
        }

        return new VaultClient(settings);
    }

    private static IVaultClient CreateVaultClientFromHttpClient(HashicorpVaultConfiguration config, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(httpClient);

        var token = string.IsNullOrWhiteSpace(config.Token) ? "unconfigured" : config.Token;
        IAuthMethodInfo authMethod = new TokenAuthMethodInfo(token);
        var settings = new VaultClientSettings(config.ServerUrl.AbsoluteUri, authMethod)
        {
            VaultServiceTimeout = config.Timeout,
            Namespace = config.Namespace,
            MyHttpClientProviderFunc = _ => httpClient
        };

        return new VaultClient(settings);
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _injectedHttpClient?.Dispose();
        }
    }
}
