using System.Text.Json;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Manages multi-account external compute provider profiles with explicit selection, secret-reference validation, and audit logging.
/// Never performs automatic fallback, account rotation, or quota aggregation.
/// </summary>
/// <param name="repository">Provider profile persistence port.</param>
/// <param name="secretResolver">External secret reference resolver.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class ProviderProfileService(
    IProviderProfileRepository repository,
    ISecretReferenceResolver secretResolver,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider) : IProviderProfileService
{
    /// <summary>
    /// Creates a new multi-account provider profile.
    /// </summary>
    public async Task<ApplicationResult<ProviderAccountProfile>> CreateAsync(
        string actorUserId,
        ComputeProviderKind provider,
        string name,
        string? accountLabel,
        string? secretReference,
        string? providerMetadataJson,
        bool isDefault,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateInputs(provider, name, secretReference, providerMetadataJson);
        if (errors.Count > 0)
        {
            return ApplicationResult<ProviderAccountProfile>.ValidationFailed("Provider profile failed validation.", errors);
        }

        if (await repository.ExistsByNameAsync(provider, name, excludeId: null, cancellationToken))
        {
            return ApplicationResult<ProviderAccountProfile>.Conflict(
                $"A provider profile named '{name.Trim()}' already exists for provider '{provider}'.");
        }

        var now = timeProvider.GetUtcNow();
        if (isDefault)
        {
            await ClearExistingDefaultsAsync(provider, excludeId: null, now, cancellationToken);
        }

        var profile = ProviderAccountProfile.Create(
            provider,
            name,
            accountLabel,
            isEnabled,
            isDefault,
            providerMetadataJson,
            secretReference!,
            now);

        await repository.AddAsync(profile, cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "provider_profile.created",
                actorUserId,
                profile.Id.ToString("D"),
                succeeded: true,
                details: $"Created provider profile '{profile.DisplayName}' for '{profile.Provider}' (default={profile.IsDefault}, enabled={profile.IsEnabled}).",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<ProviderAccountProfile>.Success(profile);
    }

    /// <summary>
    /// Lists all configured provider account profiles, optionally filtered by provider.
    /// </summary>
    public Task<IReadOnlyList<ProviderAccountProfile>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        return repository.ListAsync(provider, cancellationToken);
    }

    /// <summary>
    /// Retrieves a single provider account profile by identifier.
    /// </summary>
    public async Task<ApplicationResult<ProviderAccountProfile>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        return profile is null
            ? ApplicationResult<ProviderAccountProfile>.NotFound($"Provider profile '{id}' was not found.")
            : ApplicationResult<ProviderAccountProfile>.Success(profile);
    }

    /// <summary>
    /// Updates an existing provider account profile.
    /// </summary>
    public async Task<ApplicationResult<ProviderAccountProfile>> UpdateAsync(
        string actorUserId,
        Guid id,
        string name,
        string? accountLabel,
        string? secretReference,
        string? providerMetadataJson,
        bool isDefault,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<ProviderAccountProfile>.NotFound($"Provider profile '{id}' was not found.");
        }

        var errors = ValidateInputs(profile.Provider, name, secretReference, providerMetadataJson);
        if (errors.Count > 0)
        {
            return ApplicationResult<ProviderAccountProfile>.ValidationFailed("Provider profile update failed validation.", errors);
        }

        if (await repository.ExistsByNameAsync(profile.Provider, name, excludeId: id, cancellationToken))
        {
            return ApplicationResult<ProviderAccountProfile>.Conflict(
                $"Another provider profile named '{name.Trim()}' already exists for provider '{profile.Provider}'.");
        }

        var now = timeProvider.GetUtcNow();
        if (isDefault)
        {
            await ClearExistingDefaultsAsync(profile.Provider, excludeId: id, now, cancellationToken);
        }

        profile.Update(name, accountLabel, isEnabled, providerMetadataJson, secretReference!, now);
        profile.SetDefault(isDefault, now);
        await repository.UpdateAsync(profile, cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "provider_profile.updated",
                actorUserId,
                profile.Id.ToString("D"),
                succeeded: true,
                details: $"Updated provider profile '{profile.DisplayName}' for '{profile.Provider}' (default={profile.IsDefault}, enabled={profile.IsEnabled}).",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<ProviderAccountProfile>.Success(profile);
    }

    /// <summary>
    /// Marks a profile as the explicit default for its provider.
    /// </summary>
    public async Task<ApplicationResult<ProviderAccountProfile>> SetDefaultAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<ProviderAccountProfile>.NotFound($"Provider profile '{id}' was not found.");
        }

        if (!profile.IsEnabled)
        {
            return ApplicationResult<ProviderAccountProfile>.Conflict(
                $"Disabled provider profile '{profile.DisplayName}' cannot be set as the default.");
        }

        var now = timeProvider.GetUtcNow();
        await ClearExistingDefaultsAsync(profile.Provider, excludeId: id, now, cancellationToken);
        profile.SetDefault(true, now);
        await repository.UpdateAsync(profile, cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "provider_profile.set_default",
                actorUserId,
                profile.Id.ToString("D"),
                succeeded: true,
                details: $"Set provider profile '{profile.DisplayName}' as explicit default for '{profile.Provider}'.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<ProviderAccountProfile>.Success(profile);
    }

    /// <summary>
    /// Validates a profile's configuration and runtime secret reference availability without exposing secret values.
    /// </summary>
    public async Task<ApplicationResult<ProviderProfileValidationResult>> ValidateAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<ProviderAccountProfile>.NotFound($"Provider profile '{id}' was not found.") is var _
                ? ApplicationResult<ProviderProfileValidationResult>.NotFound($"Provider profile '{id}' was not found.")
                : throw new InvalidOperationException();
        }

        var now = timeProvider.GetUtcNow();
        if (!profile.IsEnabled)
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: false,
                DiagnosticMessage: "Profile is disabled.",
                ValidatedAtUtc: now));
        }

        if (string.IsNullOrWhiteSpace(profile.SecretReference))
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: false,
                DiagnosticMessage: "No external secret reference is configured for this profile.",
                ValidatedAtUtc: now));
        }

        var present = await secretResolver.IsPresentAsync(profile.SecretReference, cancellationToken);
        var message = present
            ? $"Profile '{profile.DisplayName}' ({profile.Provider}) is enabled and its secret reference resolved successfully."
            : $"Secret reference '{profile.SecretReference}' could not be resolved in the encrypted Secret Store or runtime environment.";

        return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
            profile.Id,
            profile.Provider,
            profile.DisplayName,
            IsValid: present,
            SecretReferencePresent: present,
            DiagnosticMessage: message,
            ValidatedAtUtc: now));
    }

    /// <summary>
    /// Deletes a provider account profile while preserving historical provisioning records and without terminating cloud resources.
    /// </summary>
    public async Task<ApplicationResult<bool>> DeleteAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<bool>.NotFound($"Provider profile '{id}' was not found.");
        }

        var now = timeProvider.GetUtcNow();
        await repository.DeleteAsync(id, cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "provider_profile.deleted",
                actorUserId,
                id.ToString("D"),
                succeeded: true,
                details: $"Deleted provider profile '{profile.DisplayName}' ({profile.Provider}). Historical provisioning records preserved.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Clears existing default flags for sibling profiles of the same provider.
    /// </summary>
    private async Task ClearExistingDefaultsAsync(
        ComputeProviderKind provider,
        Guid? excludeId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await repository.ListAsync(provider, cancellationToken);
        foreach (var item in existing)
        {
            if (item.IsDefault && (!excludeId.HasValue || item.Id != excludeId.Value))
            {
                item.SetDefault(false, now);
                await repository.UpdateAsync(item, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Validates profile inputs before persistence.
    /// </summary>
    private static List<WorkflowValidationError> ValidateInputs(
        ComputeProviderKind provider,
        string name,
        string? secretReference,
        string? providerMetadataJson)
    {
        var errors = new List<WorkflowValidationError>();

        if (!Enum.IsDefined(provider))
        {
            errors.Add(new WorkflowValidationError("PROVIDER_PROFILE_PROVIDER_INVALID", "provider", "Unsupported compute provider."));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 128)
        {
            errors.Add(new WorkflowValidationError("PROVIDER_PROFILE_NAME_INVALID", "name", "Profile name is required and must be at most 128 characters."));
        }

        if (string.IsNullOrWhiteSpace(secretReference) || secretReference.Trim().Length > 256)
        {
            errors.Add(new WorkflowValidationError("PROVIDER_PROFILE_SECRET_REF_REQUIRED", "secretReference", "An external secret reference (e.g. 'env:RUNPOD_API_KEY') is required."));
        }

        if (!string.IsNullOrWhiteSpace(providerMetadataJson))
        {
            try
            {
                using var _ = JsonDocument.Parse(providerMetadataJson);
            }
            catch (JsonException)
            {
                errors.Add(new WorkflowValidationError("PROVIDER_PROFILE_METADATA_INVALID", "providerMetadataJson", "providerMetadataJson must be valid JSON."));
            }
        }

        return errors;
    }
}
