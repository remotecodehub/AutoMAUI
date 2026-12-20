using System.Diagnostics;
using System.Net;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Inference;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference.SelfHosted;

/// <summary>
/// Orchestrates CRUD, encrypted secret persistence, SSRF validation, strict single-model <c>/models</c> discovery,
/// live health checks, and dynamic active provider switching for self-hosted OpenAI-compatible inference profiles.
/// </summary>
internal sealed class SelfHostedInferenceService(
    ISelfHostedProfileRepository repository,
    ISecretStore secretStore,
    ISelfHostedEndpointValidator endpointValidator,
    IHttpClientFactory httpClientFactory,
    DynamicInferenceProviderRouter providerRouter,
    ISecurityAuditRepository auditRepository,
    IOptionsMonitor<InferenceOptions> inferenceOptions,
    TimeProvider timeProvider,
    ILogger<SelfHostedInferenceService> logger) : ISelfHostedInferenceService
{
    /// <summary>Concurrency gate ensuring atomic active-profile switching.</summary>
    private static readonly SemaphoreSlim SwitchGate = new(1, 1);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SelfHostedProfileDto>> ListProfilesAsync(CancellationToken cancellationToken = default)
    {
        var profiles = await repository.ListAsync(cancellationToken);
        var results = new List<SelfHostedProfileDto>(profiles.Count);
        foreach (var profile in profiles)
        {
            results.Add(await MapDtoAsync(profile, cancellationToken));
        }

        return results;
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedProfileDto>> GetProfileAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<SelfHostedProfileDto>.NotFound($"Self-hosted inference profile '{id}' was not found.");
        }

        return ApplicationResult<SelfHostedProfileDto>.Success(await MapDtoAsync(profile, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedProfileDto>> CreateProfileAsync(
        string actorUserId,
        CreateSelfHostedProfileCommand command,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                "Profile name is required.",
                [new WorkflowValidationError("SELF_HOSTED_NAME_REQUIRED", "name", "Profile name is required.")]);
        }

        if (await repository.ExistsByNameAsync(command.Name, excludeId: null, cancellationToken))
        {
            return ApplicationResult<SelfHostedProfileDto>.Conflict($"A self-hosted inference profile named '{command.Name.Trim()}' already exists.");
        }

        var destCheck = await endpointValidator.ValidateDestinationAsync(command.BaseUrl, command.AllowPrivateNetwork, cancellationToken);
        if (!destCheck.IsAllowed)
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                destCheck.SafeErrorMessage ?? "Invalid self-hosted endpoint URL.",
                [new WorkflowValidationError(destCheck.ErrorCode ?? "SELF_HOSTED_URL_INVALID", "baseUrl", destCheck.SafeErrorMessage ?? "Endpoint destination blocked.")]);
        }

        if (command.RequiresApiKey && string.IsNullOrWhiteSpace(command.ApiKey))
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                "An API key is required when RequiresApiKey is enabled.",
                [new WorkflowValidationError("SELF_HOSTED_API_KEY_REQUIRED", "apiKey", "Provide an API key when RequiresApiKey is enabled.")]);
        }

        var now = timeProvider.GetUtcNow();
        SelfHostedInferenceProfile profile;
        try
        {
            profile = SelfHostedInferenceProfile.Create(
                command.Name,
                command.BackendKind,
                command.BaseUrl,
                command.AllowPrivateNetwork,
                command.RequiresApiKey,
                secretReference: null,
                now);
        }
        catch (ArgumentException ex)
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                ex.Message,
                [new WorkflowValidationError("SELF_HOSTED_INVALID_INPUT", "profile", ex.Message)]);
        }

        if (!string.IsNullOrWhiteSpace(command.ApiKey))
        {
            var secretRef = BuildSecretReference(profile.Id);
            var storeResult = await secretStore.UpsertAsync(
                actorUserId,
                secretRef,
                command.ApiKey.Trim(),
                provider: null,
                category: "SelfHostedInference",
                description: $"API key for self-hosted inference profile '{profile.Name}'",
                overwriteExisting: true,
                ipAddress: ipAddress,
                cancellationToken: cancellationToken);

            if (!storeResult.IsSuccess)
            {
                return ApplicationResult<SelfHostedProfileDto>.RuntimeFailed(
                    storeResult.ErrorMessage ?? "Failed to store encrypted API key in Secret Store.");
            }

            profile.UpdateConfiguration(
                profile.Name,
                profile.BackendKind,
                profile.BaseUrl,
                profile.AllowPrivateNetwork,
                profile.RequiresApiKey,
                secretRef,
                credentialsChanged: true,
                now);
        }

        await repository.AddAsync(profile, cancellationToken);
        await RecordAuditAsync("inference.selfhosted.created", actorUserId, profile.Id.ToString("D"), true, $"Created self-hosted profile '{profile.Name}' ({profile.BackendKind}).", ipAddress, now, cancellationToken);

        return ApplicationResult<SelfHostedProfileDto>.Success(await MapDtoAsync(profile, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedProfileDto>> UpdateProfileAsync(
        string actorUserId,
        Guid id,
        UpdateSelfHostedProfileCommand command,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<SelfHostedProfileDto>.NotFound($"Self-hosted inference profile '{id}' was not found.");
        }

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                "Profile name is required.",
                [new WorkflowValidationError("SELF_HOSTED_NAME_REQUIRED", "name", "Profile name is required.")]);
        }

        if (await repository.ExistsByNameAsync(command.Name, excludeId: id, cancellationToken))
        {
            return ApplicationResult<SelfHostedProfileDto>.Conflict($"Another self-hosted profile named '{command.Name.Trim()}' already exists.");
        }

        var destCheck = await endpointValidator.ValidateDestinationAsync(command.BaseUrl, command.AllowPrivateNetwork, cancellationToken);
        if (!destCheck.IsAllowed)
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                destCheck.SafeErrorMessage ?? "Invalid self-hosted endpoint URL.",
                [new WorkflowValidationError(destCheck.ErrorCode ?? "SELF_HOSTED_URL_INVALID", "baseUrl", destCheck.SafeErrorMessage ?? "Endpoint destination blocked.")]);
        }

        var now = timeProvider.GetUtcNow();
        var secretRef = profile.SecretReference;
        var credentialsChanged = false;

        if (command.ClearApiKey)
        {
            if (!string.IsNullOrWhiteSpace(secretRef))
            {
                await secretStore.DeleteAsync(actorUserId, secretRef, ipAddress, cancellationToken);
            }

            secretRef = null;
            credentialsChanged = true;
        }
        else if (!string.IsNullOrWhiteSpace(command.NewApiKey))
        {
            secretRef ??= BuildSecretReference(profile.Id);
            var storeResult = await secretStore.UpsertAsync(
                actorUserId,
                secretRef,
                command.NewApiKey.Trim(),
                provider: null,
                category: "SelfHostedInference",
                description: $"API key for self-hosted inference profile '{command.Name.Trim()}'",
                overwriteExisting: true,
                ipAddress: ipAddress,
                cancellationToken: cancellationToken);

            if (!storeResult.IsSuccess)
            {
                return ApplicationResult<SelfHostedProfileDto>.RuntimeFailed(
                    storeResult.ErrorMessage ?? "Failed to rotate encrypted API key in Secret Store.");
            }

            credentialsChanged = true;
        }

        if (command.RequiresApiKey && string.IsNullOrWhiteSpace(secretRef))
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                "An API key is required when RequiresApiKey is enabled.",
                [new WorkflowValidationError("SELF_HOSTED_API_KEY_REQUIRED", "newApiKey", "Provide an API key or disable RequiresApiKey.")]);
        }

        var wasActive = profile.IsActive;
        try
        {
            profile.UpdateConfiguration(
                command.Name,
                command.BackendKind,
                command.BaseUrl,
                command.AllowPrivateNetwork,
                command.RequiresApiKey,
                secretRef,
                credentialsChanged,
                now);
        }
        catch (ArgumentException ex)
        {
            return ApplicationResult<SelfHostedProfileDto>.ValidationFailed(
                ex.Message,
                [new WorkflowValidationError("SELF_HOSTED_INVALID_INPUT", "profile", ex.Message)]);
        }

        if (wasActive && !profile.IsActive)
        {
            providerRouter.DeactivateSelfHosted(profile.Id);
        }

        await repository.UpdateAsync(profile, cancellationToken);
        await RecordAuditAsync("inference.selfhosted.updated", actorUserId, profile.Id.ToString("D"), true, $"Updated self-hosted profile '{profile.Name}' (CredentialsRotated={credentialsChanged}).", ipAddress, now, cancellationToken);

        return ApplicationResult<SelfHostedProfileDto>.Success(await MapDtoAsync(profile, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedValidationResult>> ValidateAndDiscoverAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<SelfHostedValidationResult>.NotFound($"Self-hosted inference profile '{id}' was not found.");
        }

        var now = timeProvider.GetUtcNow();
        var probe = await ProbeModelsEndpointAsync(profile, cancellationToken);

        if (probe.IsValid && !string.IsNullOrWhiteSpace(probe.DiscoveredModelId))
        {
            profile.RecordValidationSuccess(probe.DiscoveredModelId, now);
        }
        else
        {
            var wasActive = profile.IsActive;
            profile.RecordValidationFailure(probe.Status, probe.ErrorCode ?? "SELF_HOSTED_VALIDATION_FAILED", probe.DiagnosticMessage, now);
            if (wasActive)
            {
                providerRouter.DeactivateSelfHosted(profile.Id);
            }
        }

        await repository.UpdateAsync(profile, cancellationToken);
        await RecordAuditAsync(
            "inference.selfhosted.validated",
            actorUserId,
            profile.Id.ToString("D"),
            probe.IsValid,
            probe.IsValid
                ? $"Validated self-hosted profile '{profile.Name}' and discovered single model '{probe.DiscoveredModelId}'."
                : $"Validation failed for self-hosted profile '{profile.Name}': {probe.ErrorCode}.",
            ipAddress,
            now,
            cancellationToken);

        return ApplicationResult<SelfHostedValidationResult>.Success(new SelfHostedValidationResult(
            profile.Id,
            probe.IsValid,
            profile.Status,
            profile.DiscoveredModelId,
            probe.DiscoveredModelIds.Count,
            probe.DiscoveredModelIds,
            probe.ErrorCode,
            probe.DiagnosticMessage,
            probe.LatencyMilliseconds,
            now));
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedHealthResult>> CheckHealthAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.GetByIdAsync(id, cancellationToken);
        if (profile is null)
        {
            return ApplicationResult<SelfHostedHealthResult>.NotFound($"Self-hosted inference profile '{id}' was not found.");
        }

        var now = timeProvider.GetUtcNow();
        var probe = await ProbeModelsEndpointAsync(profile, cancellationToken);

        profile.RecordHealthCheck(
            probe.IsValid,
            probe.DiscoveredModelId,
            probe.Status,
            probe.ErrorCode,
            probe.DiagnosticMessage,
            now);

        await repository.UpdateAsync(profile, cancellationToken);

        return ApplicationResult<SelfHostedHealthResult>.Success(new SelfHostedHealthResult(
            profile.Id,
            probe.IsValid,
            profile.Status,
            profile.DiscoveredModelId,
            probe.ErrorCode,
            probe.DiagnosticMessage,
            probe.LatencyMilliseconds,
            now));
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedProfileDto>> ConnectAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        await SwitchGate.WaitAsync(cancellationToken);
        try
        {
            var profile = await repository.GetByIdAsync(id, cancellationToken);
            if (profile is null)
            {
                return ApplicationResult<SelfHostedProfileDto>.NotFound($"Self-hosted inference profile '{id}' was not found.");
            }

            if (!profile.CanConnect)
            {
                return ApplicationResult<SelfHostedProfileDto>.Conflict(
                    $"Self-hosted profile '{profile.Name}' must pass connection validation and single-model discovery before it can be activated.");
            }

            var now = timeProvider.GetUtcNow();
            var all = await repository.ListAsync(cancellationToken);
            foreach (var other in all)
            {
                if (other.Id != profile.Id && other.IsActive)
                {
                    other.MarkDisconnected(now);
                    await repository.UpdateAsync(other, cancellationToken);
                }
            }

            profile.MarkConnected(now);
            await repository.UpdateAsync(profile, cancellationToken);
            providerRouter.ActivateSelfHosted(profile.Id);

            await RecordAuditAsync(
                "inference.selfhosted.connected",
                actorUserId,
                profile.Id.ToString("D"),
                true,
                $"Activated self-hosted profile '{profile.Name}' (model: '{profile.DiscoveredModelId}') dynamically without server restart.",
                ipAddress,
                now,
                cancellationToken);

            return ApplicationResult<SelfHostedProfileDto>.Success(await MapDtoAsync(profile, cancellationToken));
        }
        finally
        {
            SwitchGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<SelfHostedProfileDto>> DisconnectAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        await SwitchGate.WaitAsync(cancellationToken);
        try
        {
            var profile = await repository.GetByIdAsync(id, cancellationToken);
            if (profile is null)
            {
                return ApplicationResult<SelfHostedProfileDto>.NotFound($"Self-hosted inference profile '{id}' was not found.");
            }

            var now = timeProvider.GetUtcNow();
            profile.MarkDisconnected(now);
            await repository.UpdateAsync(profile, cancellationToken);
            providerRouter.DeactivateSelfHosted(profile.Id);

            await RecordAuditAsync(
                "inference.selfhosted.disconnected",
                actorUserId,
                profile.Id.ToString("D"),
                true,
                $"Disconnected self-hosted profile '{profile.Name}'.",
                ipAddress,
                now,
                cancellationToken);

            return ApplicationResult<SelfHostedProfileDto>.Success(await MapDtoAsync(profile, cancellationToken));
        }
        finally
        {
            SwitchGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<bool>> DeleteProfileAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        await SwitchGate.WaitAsync(cancellationToken);
        try
        {
            var profile = await repository.GetByIdAsync(id, cancellationToken);
            if (profile is null)
            {
                return ApplicationResult<bool>.NotFound($"Self-hosted inference profile '{id}' was not found.");
            }

            if (profile.IsActive)
            {
                providerRouter.DeactivateSelfHosted(profile.Id);
            }

            if (!string.IsNullOrWhiteSpace(profile.SecretReference))
            {
                await secretStore.DeleteAsync(actorUserId, profile.SecretReference, ipAddress, cancellationToken);
            }

            await repository.DeleteAsync(id, cancellationToken);
            await RecordAuditAsync(
                "inference.selfhosted.deleted",
                actorUserId,
                id.ToString("D"),
                true,
                $"Deleted self-hosted profile '{profile.Name}' and its encrypted secret.",
                ipAddress,
                timeProvider.GetUtcNow(),
                cancellationToken);

            return ApplicationResult<bool>.Success(true);
        }
        finally
        {
            SwitchGate.Release();
        }
    }

    /// <summary>
    /// Executes SSRF validation, resolves the encrypted API key dynamically, queries <c>/models</c>,
    /// and enforces the strict single-model discovery rule.
    /// </summary>
    private async Task<ModelsProbeOutcome> ProbeModelsEndpointAsync(
        SelfHostedInferenceProfile profile,
        CancellationToken cancellationToken)
    {
        var destCheck = await endpointValidator.ValidateDestinationAsync(profile.BaseUrl, profile.AllowPrivateNetwork, cancellationToken);
        if (!destCheck.IsAllowed || destCheck.ValidatedUri is null)
        {
            return new ModelsProbeOutcome(
                false,
                SelfHostedProfileStatus.Unreachable,
                null,
                [],
                destCheck.ErrorCode ?? "SELF_HOSTED_SSRF_BLOCKED",
                destCheck.SafeErrorMessage ?? "Self-hosted endpoint destination was blocked by SSRF policy.",
                null);
        }

        string? apiKey = null;
        if (!string.IsNullOrWhiteSpace(profile.SecretReference))
        {
            apiKey = await secretStore.GetValueAsync(profile.SecretReference, cancellationToken);
            if (string.IsNullOrWhiteSpace(apiKey) && profile.RequiresApiKey)
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.AuthFailed,
                    null,
                    [],
                    "SELF_HOSTED_SECRET_MISSING",
                    "The encrypted API key referenced by this profile is missing. Replace the credential and re-validate.",
                    null);
            }
        }
        else if (profile.RequiresApiKey)
        {
            return new ModelsProbeOutcome(
                false,
                SelfHostedProfileStatus.AuthFailed,
                null,
                [],
                "SELF_HOSTED_API_KEY_REQUIRED",
                "This profile requires an API key, but none is configured.",
                null);
        }

        var settings = inferenceOptions.CurrentValue;
        var modelsUri = SelfHostedInferenceProvider.BuildModelsUri(destCheck.ValidatedUri);
        using var request = new HttpRequestMessage(HttpMethod.Get, modelsUri);
        SelfHostedInferenceProvider.AttachOptionalBearer(request, apiKey);

        var client = httpClientFactory.CreateClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName);
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(settings.HealthCheckTimeoutSeconds, 1, 120)));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var sw = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token);
            sw.Stop();
            var latencyMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);

            if (SelfHostedInferenceProvider.IsRedirectStatus(response.StatusCode))
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.Unreachable,
                    null,
                    [],
                    "SELF_HOSTED_REDIRECT_BLOCKED",
                    "The self-hosted endpoint attempted an HTTP redirect, which is blocked for SSRF protection. Configure the final destination URL directly.",
                    latencyMs);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.AuthFailed,
                    null,
                    [],
                    "SELF_HOSTED_AUTH_FAILED",
                    $"Authentication rejected by self-hosted endpoint (HTTP {(int)response.StatusCode}). Verify or replace the API key.",
                    latencyMs);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.Unreachable,
                    null,
                    [],
                    "SELF_HOSTED_HTTP_ERROR",
                    $"Self-hosted endpoint returned HTTP {(int)response.StatusCode} from {modelsUri.AbsolutePath}.",
                    latencyMs);
            }

            var (body, exceeded) = await SelfHostedInferenceProvider.ReadBoundedAsync(response, settings.MaxResponseBytes, linkedCts.Token);
            if (exceeded)
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.ModelDiscoveryFailed,
                    null,
                    [],
                    "SELF_HOSTED_RESPONSE_TOO_LARGE",
                    "The /models response exceeded the maximum allowed size.",
                    latencyMs);
            }

            if (!SelfHostedInferenceProvider.TryExtractUsableModelIds(body, out var models))
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.ModelDiscoveryFailed,
                    null,
                    [],
                    "SELF_HOSTED_INVALID_MODELS_PAYLOAD",
                    "The endpoint did not return a valid OpenAI-compatible /models JSON object with a 'data' array.",
                    latencyMs);
            }

            if (models.Count == 0)
            {
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.ModelDiscoveryFailed,
                    null,
                    models,
                    "SELF_HOSTED_NO_MODELS_FOUND",
                    "Connection succeeded, but zero usable models were returned by /models. Load exactly one model on your self-hosted server and test again.",
                    latencyMs);
            }

            if (models.Count > 1)
            {
                var preview = string.Join(", ", models.Take(5));
                return new ModelsProbeOutcome(
                    false,
                    SelfHostedProfileStatus.ModelDiscoveryFailed,
                    null,
                    models,
                    "SELF_HOSTED_MULTIPLE_MODELS_FOUND",
                    $"Multiple models ({models.Count}) were returned by /models ({preview}). AutoMAUI automatic discovery requires an endpoint serving exactly one usable model.",
                    latencyMs);
            }

            return new ModelsProbeOutcome(
                true,
                SelfHostedProfileStatus.Valid,
                models[0],
                models,
                null,
                $"Connection verified. Automatically discovered single usable model: '{models[0]}'.",
                latencyMs);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new ModelsProbeOutcome(
                false,
                SelfHostedProfileStatus.Unreachable,
                null,
                [],
                "SELF_HOSTED_TIMEOUT",
                $"Timed out waiting for {modelsUri.AbsolutePath} after {settings.HealthCheckTimeoutSeconds}s.",
                null);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Self-hosted endpoint unreachable during /models discovery for profile '{ProfileName}'.", profile.Name);
            return new ModelsProbeOutcome(
                false,
                SelfHostedProfileStatus.Unreachable,
                null,
                [],
                "SELF_HOSTED_UNREACHABLE",
                "Unable to reach the configured self-hosted endpoint. Verify the host, port, TLS certificate, and firewall rules.",
                null);
        }
    }

    /// <summary>Builds the canonical encrypted secret reference for a self-hosted profile.</summary>
    internal static string BuildSecretReference(Guid profileId) => $"{ISecretStore.ReferencePrefix}selfhosted.{profileId:N}";

    /// <summary>Maps a domain profile to a secret-free DTO.</summary>
    private async Task<SelfHostedProfileDto> MapDtoAsync(SelfHostedInferenceProfile profile, CancellationToken cancellationToken)
    {
        var hasKey = !string.IsNullOrWhiteSpace(profile.SecretReference) &&
                     await secretStore.ExistsAsync(profile.SecretReference, cancellationToken);

        return new SelfHostedProfileDto(
            profile.Id,
            profile.Name,
            profile.BackendKind,
            profile.BaseUrl,
            profile.AllowPrivateNetwork,
            profile.RequiresApiKey,
            hasKey,
            profile.SecretReference,
            profile.DiscoveredModelId,
            profile.Status,
            profile.IsActive,
            profile.CanConnect,
            profile.LastValidatedAtUtc,
            profile.LastHealthCheckAtUtc,
            profile.LastErrorCode,
            profile.LastErrorMessage,
            profile.CreatedAtUtc,
            profile.UpdatedAtUtc);
    }

    /// <summary>Appends a secret-free audit entry.</summary>
    private Task RecordAuditAsync(
        string eventType,
        string actorUserId,
        string targetId,
        bool succeeded,
        string details,
        string? ipAddress,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        auditRepository.AddAsync(
            new SecurityAuditEntry(Guid.NewGuid(), eventType, actorUserId, targetId, succeeded, details, ipAddress, now),
            cancellationToken);

    /// <summary>Internal result of probing <c>/models</c>.</summary>
    private sealed record ModelsProbeOutcome(
        bool IsValid,
        SelfHostedProfileStatus Status,
        string? DiscoveredModelId,
        IReadOnlyList<string> DiscoveredModelIds,
        string? ErrorCode,
        string DiagnosticMessage,
        double? LatencyMilliseconds);
}
