using System.Net;
using System.Text;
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
/// Manages multi-account external compute provider profiles with explicit selection, granular credential validation, and audit logging.
/// Never performs automatic fallback, account rotation, or quota aggregation.
/// </summary>
/// <param name="repository">Provider profile persistence port.</param>
/// <param name="secretResolver">External/encrypted secret reference resolver.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="timeProvider">UTC time provider.</param>
/// <param name="httpClientFactory">Optional HTTP client factory for live provider credential verification (e.g., Google OAuth ADC refresh check).</param>
internal sealed class ProviderProfileService(
    IProviderProfileRepository repository,
    ISecretReferenceResolver secretResolver,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider,
    IHttpClientFactory? httpClientFactory = null) : IProviderProfileService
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
    /// Validates a profile's configuration, credential payload structure, and optional live provider authorization
    /// without exposing secret values.
    /// </summary>
    public async Task<ApplicationResult<ProviderProfileValidationResult>> ValidateAsync(
        Guid id,
        bool verifyWithProvider = false,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<ProviderProfileValidationResult>.NotFound($"Provider profile '{id}' was not found.");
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
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Disabled,
                VerifiedWithProvider: false,
                RecommendedAction: "Enable the profile before validating or provisioning."));
        }

        if (string.IsNullOrWhiteSpace(profile.SecretReference))
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: false,
                DiagnosticMessage: "No secret reference is configured for this profile.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Missing,
                VerifiedWithProvider: false,
                RecommendedAction: "Store a credential in the encrypted Secret Store and bind its secret:... reference to this profile."));
        }

        var resolvedSecret = await secretResolver.ResolveAsync(profile.SecretReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(resolvedSecret))
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: false,
                DiagnosticMessage: $"Secret reference '{profile.SecretReference}' could not be resolved in the encrypted Secret Store or runtime environment.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Missing,
                VerifiedWithProvider: false,
                RecommendedAction: "Use 'Reauthenticate / Rotate Credential' to store a fresh credential in the encrypted Secret Store."));
        }

        if (profile.Provider == ComputeProviderKind.GoogleColab)
        {
            return await ValidateColabCredentialAsync(profile, resolvedSecret, verifyWithProvider, now, cancellationToken);
        }

        return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
            profile.Id,
            profile.Provider,
            profile.DisplayName,
            IsValid: true,
            SecretReferencePresent: true,
            DiagnosticMessage: $"Profile '{profile.DisplayName}' ({profile.Provider}) is enabled and its secret reference resolved successfully.",
            ValidatedAtUtc: now,
            CredentialStatus: CredentialValidationStatus.Valid,
            VerifiedWithProvider: false));
    }

    /// <summary>
    /// Validates Google Colab ADC Base64/JSON structure and optionally tests OAuth refresh-token validity against Google's token endpoint
    /// without logging or returning any tokens.
    /// </summary>
    private async Task<ApplicationResult<ProviderProfileValidationResult>> ValidateColabCredentialAsync(
        ProviderAccountProfile profile,
        string resolvedSecret,
        bool verifyWithProvider,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(resolvedSecret.Trim());
        }
        catch (FormatException)
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: true,
                DiagnosticMessage: "Stored Colab ADC credential is not valid Base64.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Malformed,
                VerifiedWithProvider: false,
                RecommendedAction: "Reauthenticate Google Colab ADC and submit the Base64-encoded application_default_credentials.json."));
        }

        string? clientId;
        string? clientSecret;
        string? refreshToken;
        try
        {
            using var doc = JsonDocument.Parse(decoded);
            var root = doc.RootElement;
            clientId = root.TryGetProperty("client_id", out var cid) && cid.ValueKind == JsonValueKind.String ? cid.GetString() : null;
            clientSecret = root.TryGetProperty("client_secret", out var cs) && cs.ValueKind == JsonValueKind.String ? cs.GetString() : null;
            refreshToken = root.TryGetProperty("refresh_token", out var rt) && rt.ValueKind == JsonValueKind.String ? rt.GetString() : null;
        }
        catch (JsonException)
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: true,
                DiagnosticMessage: "Stored Colab ADC credential is not valid JSON.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Malformed,
                VerifiedWithProvider: false,
                RecommendedAction: "Reauthenticate Google Colab ADC and upload a valid Base64-encoded ADC JSON file."));
        }

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(refreshToken))
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: true,
                DiagnosticMessage: "Colab ADC JSON is missing required 'client_id' or 'refresh_token' fields.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Malformed,
                VerifiedWithProvider: false,
                RecommendedAction: "Run interactive Google ADC login and rotate the credential in Provider Profiles."));
        }

        if (!verifyWithProvider || httpClientFactory is null || string.IsNullOrWhiteSpace(clientSecret))
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: true,
                SecretReferencePresent: true,
                DiagnosticMessage: $"Profile '{profile.DisplayName}' (GoogleColab) is enabled and its ADC JSON structure is valid. Use 'Verify with Provider' to test live OAuth refresh validity.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.Valid,
                VerifiedWithProvider: false));
        }

        try
        {
            var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["refresh_token"] = refreshToken,
                ["grant_type"] = "refresh_token"
            });

            using var response = await client.PostAsync("https://oauth2.googleapis.com/token", content, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                    profile.Id,
                    profile.Provider,
                    profile.DisplayName,
                    IsValid: true,
                    SecretReferencePresent: true,
                    DiagnosticMessage: "Google OAuth ADC refresh token verified live with Google's OAuth token endpoint.",
                    ValidatedAtUtc: now,
                    CredentialStatus: CredentialValidationStatus.Valid,
                    VerifiedWithProvider: true));
            }

            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var lower = errorBody.ToLowerInvariant();
            var (status, message) = lower switch
            {
                _ when lower.Contains("invalid_grant") && lower.Contains("expired") => (CredentialValidationStatus.Expired, "Google OAuth ADC refresh token has expired."),
                _ when lower.Contains("invalid_grant") => (CredentialValidationStatus.Revoked, "Google OAuth ADC refresh token was revoked or expired (invalid_grant)."),
                _ when lower.Contains("unauthorized_client") || response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (CredentialValidationStatus.Unauthorized, "Google OAuth client rejected the ADC credentials."),
                _ => (CredentialValidationStatus.RefreshFailed, $"Google OAuth token refresh failed with HTTP {(int)response.StatusCode}.")
            };

            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: true,
                DiagnosticMessage: message,
                ValidatedAtUtc: now,
                CredentialStatus: status,
                VerifiedWithProvider: true,
                RecommendedAction: "Reauthenticate Google Colab ADC interactively and rotate the credential in Provider Profiles (no .env edit or server restart needed)."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return ApplicationResult<ProviderProfileValidationResult>.Success(new ProviderProfileValidationResult(
                profile.Id,
                profile.Provider,
                profile.DisplayName,
                IsValid: false,
                SecretReferencePresent: true,
                DiagnosticMessage: "Unable to reach Google OAuth token endpoint to verify ADC credentials.",
                ValidatedAtUtc: now,
                CredentialStatus: CredentialValidationStatus.ProviderUnavailable,
                VerifiedWithProvider: true,
                RecommendedAction: "Verify outbound HTTPS connectivity and retry provider verification."));
        }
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
