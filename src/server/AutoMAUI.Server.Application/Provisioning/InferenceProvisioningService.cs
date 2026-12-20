using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Provisioning;

/// <summary>
/// Coordinates inference compute provisioning, duplicate-provisioning prevention, multi-provider health checks,
/// endpoint refresh, explicit termination, and safe retry across Google Colab, RunPod, Vast.ai, Lambda Cloud, and Kaggle.
/// </summary>
/// <param name="repository">Persistence port for provisioning operations.</param>
/// <param name="providerRegistry">Registry resolving compute provider adapters.</param>
/// <param name="healthChecker">Authenticated inference endpoint readiness checker.</param>
/// <param name="options">Configured provisioning options.</param>
/// <param name="timeProvider">UTC time provider.</param>
/// <param name="profileRepository">Optional persistence port for multi-account provider profiles.</param>
/// <param name="secretResolver">Optional secret reference resolver for bound provider profiles.</param>
public sealed class InferenceProvisioningService(
    IProvisioningRepository repository,
    IComputeProviderRegistry providerRegistry,
    IInferenceEndpointHealthChecker healthChecker,
    ProvisioningOptions options,
    TimeProvider timeProvider,
    IProviderProfileRepository? profileRepository = null,
    ISecretReferenceResolver? secretResolver = null) : IInferenceProvisioningService
{
    /// <summary>
    /// Most recently computed aggregate health report cached in memory for fast status queries.
    /// </summary>
    private static AggregateInferenceHealthReport? s_latestHealthReport;

    /// <summary>
    /// Process-wide concurrency gate preventing conflicting simultaneous lifecycle mutations and duplicate provisioning races.
    /// </summary>
    private static readonly SemaphoreSlim LifecycleGate = new(1, 1);

    /// <summary>
    /// Validates and initiates provisioning on the selected compute provider.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> ProvisionAsync(
        ProvisionInferenceCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validationErrors = ValidateCommand(command);
        if (validationErrors.Count > 0)
        {
            return ApplicationResult<ProvisioningOperation>.ValidationFailed(
                "Provisioning request failed validation.",
                validationErrors);
        }

        var provider = providerRegistry.GetProvider(command.Provider);
        if (provider is null)
        {
            return ApplicationResult<ProvisioningOperation>.ValidationFailed(
                $"Compute provider '{command.Provider}' is not registered.",
                [
                    new WorkflowValidationError(
                        "PROVISION_PROVIDER_UNSUPPORTED",
                        "provider",
                        $"Compute provider '{command.Provider}' is not available.")
                ]);
        }

        var modelRepo = string.IsNullOrWhiteSpace(command.ModelRepoId)
            ? options.DefaultModelRepoId
            : command.ModelRepoId.Trim();
        var modelFile = string.IsNullOrWhiteSpace(command.ModelFilename)
            ? options.DefaultModelFilename
            : command.ModelFilename.Trim();
        var modelRev = string.IsNullOrWhiteSpace(command.ModelRevision)
            ? options.DefaultModelRevision
            : command.ModelRevision.Trim();
        var contextSize = command.ContextSize ?? options.DefaultContextSize;
        var gpuLayers = command.GpuLayers ?? options.DefaultGpuLayers;
        var dockerImage = string.IsNullOrWhiteSpace(command.DockerImage)
            ? options.DefaultDockerImage
            : command.DockerImage.Trim();
        var gpuType = string.IsNullOrWhiteSpace(command.GpuType)
            ? ResolveDefaultGpu(command.Provider)
            : command.GpuType.Trim();
        var colabSession = command.Provider == ComputeProviderKind.GoogleColab
            ? (string.IsNullOrWhiteSpace(command.ColabSessionName) ? options.Colab.DefaultSessionName : command.ColabSessionName.Trim())
            : null;
        var kaggleExecutionMode = command.Provider == ComputeProviderKind.Kaggle
            ? ResolveKaggleExecutionMode(command.KaggleExecutionMode)
            : (KaggleExecutionMode?)null;
        var effectiveTunnelMode = command.Provider == ComputeProviderKind.Kaggle
            ? TunnelMode.None
            : command.TunnelMode;

        if (!command.AllowDuplicateActive)
        {
            var existing = await repository.FindActiveDuplicateAsync(command.Provider, modelFile, cancellationToken);
            if (existing is not null)
            {
                return ApplicationResult<ProvisioningOperation>.Conflict(
                    $"An active provisioning operation ('{existing.Id}', state '{existing.State}') already exists for provider '{command.Provider}' and model '{modelFile}'.");
            }
        }

        ProviderAccountProfile? boundProfile = null;
        string? resolvedProfileSecret = null;

        if (profileRepository is not null)
        {
            if (command.ProviderProfileId.HasValue)
            {
                boundProfile = await profileRepository.GetByIdAsync(command.ProviderProfileId.Value, cancellationToken);
                if (boundProfile is null)
                {
                    return ApplicationResult<ProvisioningOperation>.NotFound(
                        $"Provider account profile '{command.ProviderProfileId.Value}' was not found.");
                }

                if (boundProfile.Provider != command.Provider)
                {
                    return ApplicationResult<ProvisioningOperation>.ValidationFailed(
                        "Provider account profile does not match the requested compute provider.",
                        [
                            new WorkflowValidationError(
                                "PROVIDER_PROFILE_MISMATCH",
                                "providerProfileId",
                                $"Profile '{boundProfile.DisplayName}' belongs to '{boundProfile.Provider}', not '{command.Provider}'.")
                        ]);
                }

                if (!boundProfile.IsEnabled)
                {
                    return ApplicationResult<ProvisioningOperation>.Conflict(
                        $"Provider account profile '{boundProfile.DisplayName}' is disabled and cannot be used for provisioning. No automatic fallback to another account is performed.");
                }
            }
            else
            {
                // Use an explicitly configured default enabled profile for this provider if one exists.
                // Never rotate between multiple profiles or fall back across accounts.
                boundProfile = await profileRepository.GetDefaultForProviderAsync(command.Provider, cancellationToken);
            }

            if (boundProfile is not null && !string.IsNullOrWhiteSpace(boundProfile.SecretReference))
            {
                resolvedProfileSecret = secretResolver is null
                    ? null
                    : await secretResolver.ResolveAsync(boundProfile.SecretReference, cancellationToken);
                if (string.IsNullOrWhiteSpace(resolvedProfileSecret))
                {
                    return ApplicationResult<ProvisioningOperation>.ValidationFailed(
                        $"Secret reference '{boundProfile.SecretReference}' for provider profile '{boundProfile.DisplayName}' could not be resolved.",
                        [
                            new WorkflowValidationError(
                                "PROVIDER_PROFILE_SECRET_UNAVAILABLE",
                                "providerProfileId",
                                $"The secret reference configured for profile '{boundProfile.DisplayName}' could not be resolved from the encrypted Secret Store or runtime environment. No automatic fallback to another account is performed.")
                        ]);
                }
            }
        }

        var operation = ProvisioningOperation.Create(
            command.Provider,
            modelRepo,
            modelFile,
            modelRev,
            gpuType,
            command.GpuCount,
            command.MinVramGb,
            contextSize,
            gpuLayers,
            effectiveTunnelMode,
            colabSession,
            timeProvider.GetUtcNow(),
            kaggleExecutionMode?.ToString(),
            boundProfile?.Id);

        if (boundProfile is not null && profileRepository is not null)
        {
            boundProfile.MarkUsed(timeProvider.GetUtcNow());
            await profileRepository.UpdateAsync(boundProfile, cancellationToken);
        }

        await repository.AddAsync(operation, cancellationToken);

        return await ExecuteProvisioningAsync(
            operation,
            provider,
            dockerImage,
            command.MaxHourlyPriceUsd,
            kaggleExecutionMode,
            command.KaggleKernelSlug,
            resolvedProfileSecret,
            boundProfile?.NonSecretConfigJson,
            cancellationToken);
    }

    /// <summary>
    /// Lists non-archived tracked inference instances.
    /// </summary>
    public async Task<IReadOnlyList<ProvisioningOperation>> ListInstancesAsync(CancellationToken cancellationToken = default)
    {
        return await ListInstancesAsync(includeArchived: false, cancellationToken);
    }

    /// <summary>
    /// Lists tracked inference instances, optionally including archived historical records.
    /// </summary>
    public async Task<IReadOnlyList<ProvisioningOperation>> ListInstancesAsync(
        bool includeArchived,
        CancellationToken cancellationToken = default)
    {
        var all = await repository.ListAllAsync(cancellationToken);
        return includeArchived
            ? all
            : all.Where(static op => !op.IsArchived).ToArray();
    }

    /// <summary>
    /// Connects a ready instance as the authoritative active inference endpoint, disconnecting any previously connected instance.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> ConnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        await LifecycleGate.WaitAsync(cancellationToken);
        try
        {
            var op = await repository.GetByIdAsync(instanceId, cancellationToken);
            if (op is null || op.IsArchived)
            {
                return ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.");
            }

            if (!op.SupportsLiveInferenceEndpoint)
            {
                return ApplicationResult<ProvisioningOperation>.ValidationFailed(
                    $"Provider '{op.Provider}' does not support live inference endpoint connections.",
                    [new WorkflowValidationError("PROVISION_CONNECT_UNSUPPORTED", "instanceId", $"Provider '{op.Provider}' is batch-only and cannot be connected as a live inference endpoint.")]);
            }

            var now = timeProvider.GetUtcNow();
            try
            {
                op.MarkConnected(now);
            }
            catch (ProvisioningDomainException ex)
            {
                return ApplicationResult<ProvisioningOperation>.Conflict(ex.Message);
            }

            // Enforce single active connected inference endpoint across all instances.
            var all = await repository.ListAllAsync(cancellationToken);
            foreach (var other in all)
            {
                if (other.Id != op.Id && other.IsConnected)
                {
                    other.MarkDisconnected(now);
                    await repository.UpdateAsync(other, cancellationToken);
                }
            }

            await repository.UpdateAsync(op, cancellationToken);
            return ApplicationResult<ProvisioningOperation>.Success(op);
        }
        finally
        {
            LifecycleGate.Release();
        }
    }

    /// <summary>
    /// Disconnects an active instance locally from inference routing without terminating the remote compute resource.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> DisconnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        await LifecycleGate.WaitAsync(cancellationToken);
        try
        {
            var op = await repository.GetByIdAsync(instanceId, cancellationToken);
            if (op is null || op.IsArchived)
            {
                return ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.");
            }

            op.MarkDisconnected(timeProvider.GetUtcNow());
            await repository.UpdateAsync(op, cancellationToken);
            return ApplicationResult<ProvisioningOperation>.Success(op);
        }
        finally
        {
            LifecycleGate.Release();
        }
    }

    /// <summary>
    /// Safely archives a local historical instance record after verifying remote state where possible.
    /// Failed or terminated records can always be archived; active records require remote verification or explicit force when unreachable.
    /// </summary>
    public async Task<ApplicationResult<ArchiveInstanceResult>> ArchiveAsync(
        Guid instanceId,
        bool forceWhenRemoteUnreachable = false,
        CancellationToken cancellationToken = default)
    {
        await LifecycleGate.WaitAsync(cancellationToken);
        try
        {
            var op = await repository.GetByIdAsync(instanceId, cancellationToken);
            if (op is null)
            {
                return ApplicationResult<ArchiveInstanceResult>.NotFound($"Provisioned instance '{instanceId}' was not found.");
            }

            var now = timeProvider.GetUtcNow();
            if (op.IsArchived)
            {
                return ApplicationResult<ArchiveInstanceResult>.Success(new ArchiveInstanceResult(
                    op.Id,
                    Archived: true,
                    RemoteCleanupVerified: op.State is ProvisioningLifecycleState.Terminated or ProvisioningLifecycleState.Failed or ProvisioningLifecycleState.Completed,
                    DiagnosticMessage: "Instance record was already archived.",
                    ArchivedAtUtc: op.ArchivedAtUtc ?? now));
            }

            var remoteCleanupVerified = op.State is ProvisioningLifecycleState.Terminated or ProvisioningLifecycleState.Completed
                || (op.State == ProvisioningLifecycleState.Failed && string.IsNullOrWhiteSpace(op.ProviderResourceId));

            if (!remoteCleanupVerified)
            {
                var provider = providerRegistry.GetProvider(op.Provider);
                if (provider is not null && !string.IsNullOrWhiteSpace(op.ProviderResourceId))
                {
                    try
                    {
                        var remoteStatus = await provider.GetStatusAsync(op, cancellationToken);
                        if (!remoteStatus.IsReachable || remoteStatus.State is ProvisioningLifecycleState.Terminated or ProvisioningLifecycleState.Failed or ProvisioningLifecycleState.Completed)
                        {
                            remoteCleanupVerified = true;
                        }
                        else if (op.State != ProvisioningLifecycleState.Failed)
                        {
                            return ApplicationResult<ArchiveInstanceResult>.Conflict(
                                $"Remote instance '{op.ProviderResourceId}' on '{op.Provider}' is still active ({remoteStatus.State}). Terminate it first before archiving.");
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        if (!forceWhenRemoteUnreachable && op.State != ProvisioningLifecycleState.Failed)
                        {
                            return ApplicationResult<ArchiveInstanceResult>.Conflict(
                                $"Remote provider '{op.Provider}' could not be reached to verify cleanup. Retry with forceWhenRemoteUnreachable=true to archive the local record anyway.");
                        }
                    }
                }
                else if (op.State != ProvisioningLifecycleState.Failed && !forceWhenRemoteUnreachable)
                {
                    return ApplicationResult<ArchiveInstanceResult>.Conflict(
                        $"Instance '{op.Id}' is in state '{op.State}'. Terminate it or pass forceWhenRemoteUnreachable=true to archive.");
                }
            }

            op.MarkArchived(now);
            await repository.UpdateAsync(op, cancellationToken);

            var diag = remoteCleanupVerified
                ? $"Archived instance '{op.Id}' ({op.Provider}); no active remote resource detected."
                : $"Archived local record '{op.Id}' ({op.Provider}), but remote cleanup could not be verified because the provider was unreachable or unverified.";

            return ApplicationResult<ArchiveInstanceResult>.Success(new ArchiveInstanceResult(
                op.Id,
                Archived: true,
                RemoteCleanupVerified: remoteCleanupVerified,
                DiagnosticMessage: diag,
                ArchivedAtUtc: now));
        }
        finally
        {
            LifecycleGate.Release();
        }
    }

    /// <summary>
    /// Reconciles stale, orphaned, and failed non-archived instance records against lifecycle timeouts and provider status.
    /// </summary>
    public async Task<ReconcileInstancesReport> ReconcileAsync(CancellationToken cancellationToken = default)
    {
        await LifecycleGate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            var instances = (await repository.ListAllAsync(cancellationToken))
                .Where(static op => !op.IsArchived)
                .ToArray();

            var actions = new List<string>();
            var reconciledToFailed = 0;
            var disconnected = 0;

            foreach (var op in instances)
            {
                var isTransientInProgress = op.State is ProvisioningLifecycleState.Requested
                    or ProvisioningLifecycleState.Provisioning
                    or ProvisioningLifecycleState.Starting
                    or ProvisioningLifecycleState.DownloadingModel
                    or ProvisioningLifecycleState.StartingInference
                    or ProvisioningLifecycleState.EstablishingTunnel
                    or ProvisioningLifecycleState.ExecutingNotebook;

                if (isTransientInProgress && (now - op.UpdatedAtUtc) > TimeSpan.FromMinutes(30))
                {
                    op.MarkFailed("PROVISION_RECONCILED_STALE", "Orphaned provisioning operation exceeded 30 minutes without progress and was reconciled to Failed.", now);
                    await repository.UpdateAsync(op, cancellationToken);
                    reconciledToFailed++;
                    actions.Add($"Marked stale {op.Provider} instance '{op.Id}' as Failed.");
                    continue;
                }

                if (op.IsConnected && (op.State != ProvisioningLifecycleState.Ready || op.IsStaleEndpoint || string.IsNullOrWhiteSpace(op.InferenceEndpoint)))
                {
                    op.MarkDisconnected(now);
                    await repository.UpdateAsync(op, cancellationToken);
                    disconnected++;
                    actions.Add($"Disconnected non-ready {op.Provider} instance '{op.Id}' from active routing.");
                }
            }

            return new ReconcileInstancesReport(
                EvaluatedCount: instances.Length,
                ReconciledToFailedCount: reconciledToFailed,
                DisconnectedCount: disconnected,
                Actions: actions,
                ReconciledAtUtc: now);
        }
        finally
        {
            LifecycleGate.Release();
        }
    }

    /// <summary>
    /// Lists currently active inference instances.
    /// </summary>
    public Task<IReadOnlyList<ProvisioningOperation>> ListActiveInstancesAsync(CancellationToken cancellationToken = default)
    {
        return repository.ListActiveAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves a specific provisioning operation by identifier.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> GetInstanceAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        if (instanceId == Guid.Empty)
        {
            return ApplicationResult<ProvisioningOperation>.NotFound("Provisioned instance was not found.");
        }

        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        return op is null
            ? ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.")
            : ApplicationResult<ProvisioningOperation>.Success(op);
    }

    /// <summary>
    /// Retrieves Colab notebook execution and session status without triggering re-provisioning.
    /// </summary>
    public async Task<ApplicationResult<ComputeInstanceStatusResult>> GetColabStatusAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        if (op is null)
        {
            return ApplicationResult<ComputeInstanceStatusResult>.NotFound($"Provisioned instance '{instanceId}' was not found.");
        }

        if (op.Provider != ComputeProviderKind.GoogleColab)
        {
            return ApplicationResult<ComputeInstanceStatusResult>.ValidationFailed(
                "Colab status is only available for GoogleColab instances.",
                [new WorkflowValidationError("PROVISION_NOT_COLAB", "instanceId", "The specified instance is not a Google Colab notebook instance.")]);
        }

        var provider = providerRegistry.GetProvider(ComputeProviderKind.GoogleColab);
        if (provider is null)
        {
            return ApplicationResult<ComputeInstanceStatusResult>.RuntimeFailed("Google Colab provider is not registered.");
        }

        var status = await provider.GetStatusAsync(op, cancellationToken);
        if (!string.IsNullOrWhiteSpace(status.NotebookExecutionStatus))
        {
            op.TransitionTo(status.State, timeProvider.GetUtcNow(), notebookExecutionStatus: status.NotebookExecutionStatus);
            await repository.UpdateAsync(op, cancellationToken);
        }

        return ApplicationResult<ComputeInstanceStatusResult>.Success(status);
    }

    /// <summary>
    /// Retrieves the currently connected ready active inference instance (falling back to the most recently ready active instance).
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> GetCurrentReadyEndpointAsync(
        CancellationToken cancellationToken = default)
    {
        var active = await repository.ListActiveAsync(cancellationToken);
        var ready = active
            .Where(static op =>
                !op.IsArchived &&
                op.SupportsLiveInferenceEndpoint &&
                op.State == ProvisioningLifecycleState.Ready &&
                !string.IsNullOrWhiteSpace(op.InferenceEndpoint) &&
                !op.IsStaleEndpoint)
            .OrderByDescending(static op => op.IsConnected)
            .ThenByDescending(static op => op.LastHealthCheckAtUtc ?? op.UpdatedAtUtc)
            .FirstOrDefault();

        return ready is null
            ? ApplicationResult<ProvisioningOperation>.NotFound("No ready inference endpoint is currently available.")
            : ApplicationResult<ProvisioningOperation>.Success(ready);
    }

    /// <summary>
    /// Evaluates every active inference instance independently so one unavailable provider never blocks checking others.
    /// </summary>
    public async Task<AggregateInferenceHealthReport> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var active = await repository.ListActiveAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (active.Count == 0)
        {
            var empty = new AggregateInferenceHealthReport(
                InferenceHealthAggregateStatus.NotConfigured,
                now,
                HealthyCount: 0,
                TotalCheckedCount: 0,
                Instances: []);
            s_latestHealthReport = empty;
            return empty;
        }

        var reports = new List<InferenceInstanceHealthReport>(active.Count);
        foreach (var instance in active)
        {
            var report = await EvaluateSingleInstanceHealthAsync(instance, cancellationToken);
            reports.Add(report);
        }

        var healthyCount = reports.Count(static r => r.OperationalState == ProvisioningLifecycleState.Ready && r.SmokeTestSucceeded);
        var aggregate = healthyCount == reports.Count
            ? InferenceHealthAggregateStatus.Healthy
            : healthyCount > 0
                ? InferenceHealthAggregateStatus.Degraded
                : InferenceHealthAggregateStatus.Unhealthy;

        var summary = new AggregateInferenceHealthReport(
            aggregate,
            timeProvider.GetUtcNow(),
            healthyCount,
            reports.Count,
            reports);

        s_latestHealthReport = summary;
        return summary;
    }

    /// <summary>
    /// Evaluates readiness for a single inference instance.
    /// </summary>
    public async Task<ApplicationResult<InferenceInstanceHealthReport>> CheckInstanceHealthAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        if (op is null)
        {
            return ApplicationResult<InferenceInstanceHealthReport>.NotFound($"Provisioned instance '{instanceId}' was not found.");
        }

        var report = await EvaluateSingleInstanceHealthAsync(op, cancellationToken);
        return ApplicationResult<InferenceInstanceHealthReport>.Success(report);
    }

    /// <summary>
    /// Returns the most recently cached aggregate inference health report.
    /// </summary>
    public AggregateInferenceHealthReport? GetLatestHealthReport() => s_latestHealthReport;

    /// <summary>
    /// Explicitly terminates an instance or Colab session through its compute provider.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> TerminateAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        if (op is null)
        {
            return ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.");
        }

        if (op.State == ProvisioningLifecycleState.Terminated)
        {
            return ApplicationResult<ProvisioningOperation>.Conflict($"Provisioned instance '{instanceId}' is already terminated.");
        }

        op.MarkTerminating(timeProvider.GetUtcNow());
        await repository.UpdateAsync(op, cancellationToken);

        var provider = providerRegistry.GetProvider(op.Provider);
        if (provider is not null && !string.IsNullOrWhiteSpace(op.ProviderResourceId))
        {
            try
            {
                await provider.TerminateAsync(op, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                op.MarkFailed("PROVIDER_TERMINATE_FAILED", "Provider termination call failed; verify resource cleanup manually.", timeProvider.GetUtcNow());
                await repository.UpdateAsync(op, CancellationToken.None);
                return ApplicationResult<ProvisioningOperation>.RuntimeFailed(
                    $"Failed to terminate instance '{instanceId}' cleanly on provider '{op.Provider}'.");
            }
        }

        op.MarkTerminated(timeProvider.GetUtcNow());
        await repository.UpdateAsync(op, CancellationToken.None);
        return ApplicationResult<ProvisioningOperation>.Success(op);
    }

    /// <summary>
    /// Safely retries a failed or unhealthy provisioning operation.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> RetryAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        if (op is null)
        {
            return ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.");
        }

        try
        {
            op.PrepareForRetry(timeProvider.GetUtcNow());
        }
        catch (ProvisioningDomainException ex)
        {
            return ApplicationResult<ProvisioningOperation>.Conflict(ex.Message);
        }

        var provider = providerRegistry.GetProvider(op.Provider);
        if (provider is null)
        {
            return ApplicationResult<ProvisioningOperation>.RuntimeFailed($"Compute provider '{op.Provider}' is not registered.");
        }

        await repository.UpdateAsync(op, cancellationToken);
        var retryKaggleMode = op.Provider == ComputeProviderKind.Kaggle
            ? ResolveKaggleExecutionMode(Enum.TryParse<KaggleExecutionMode>(op.ExecutionMode, true, out var parsed) ? parsed : null)
            : (KaggleExecutionMode?)null;

        string? retryResolvedSecret = null;
        string? retryMetadataJson = null;
        if (op.ProviderProfileId.HasValue && profileRepository is not null)
        {
            var boundProfile = await profileRepository.GetByIdAsync(op.ProviderProfileId.Value, cancellationToken);
            if (boundProfile is not null && boundProfile.IsEnabled)
            {
                retryMetadataJson = boundProfile.NonSecretConfigJson;
                if (!string.IsNullOrWhiteSpace(boundProfile.SecretReference) && secretResolver is not null)
                {
                    retryResolvedSecret = await secretResolver.ResolveAsync(boundProfile.SecretReference, cancellationToken);
                }
            }
        }

        return await ExecuteProvisioningAsync(
            op,
            provider,
            options.DefaultDockerImage,
            maxHourlyPriceUsd: null,
            retryKaggleMode,
            op.ProviderResourceId,
            retryResolvedSecret,
            retryMetadataJson,
            cancellationToken);
    }

    /// <summary>
    /// Refreshes provider-side status and endpoint metadata for an active instance.
    /// </summary>
    public async Task<ApplicationResult<ProvisioningOperation>> RefreshEndpointAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var op = await repository.GetByIdAsync(instanceId, cancellationToken);
        if (op is null)
        {
            return ApplicationResult<ProvisioningOperation>.NotFound($"Provisioned instance '{instanceId}' was not found.");
        }

        if (op.State == ProvisioningLifecycleState.Terminated)
        {
            return ApplicationResult<ProvisioningOperation>.Conflict($"Cannot refresh endpoint for terminated instance '{instanceId}'.");
        }

        var provider = providerRegistry.GetProvider(op.Provider);
        if (provider is null)
        {
            return ApplicationResult<ProvisioningOperation>.RuntimeFailed($"Compute provider '{op.Provider}' is not registered.");
        }

        var refreshed = await provider.RefreshEndpointAsync(op, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (op.SupportsLiveInferenceEndpoint && !string.IsNullOrWhiteSpace(refreshed.InferenceEndpoint))
        {
            op.UpdateEndpoint(refreshed.InferenceEndpoint, refreshed.TunnelEndpoint, now);
        }

        if (!string.IsNullOrWhiteSpace(refreshed.NotebookUrl) ||
            !string.IsNullOrWhiteSpace(refreshed.DetectedAccelerator) ||
            !string.IsNullOrWhiteSpace(refreshed.OutputArtifactsSummary))
        {
            op.UpdateNotebookMetadata(
                refreshed.NotebookUrl,
                op.ExecutionMode,
                refreshed.DetectedAccelerator,
                refreshed.OutputArtifactsSummary,
                now);
        }

        if (refreshed.State == ProvisioningLifecycleState.Completed)
        {
            op.MarkCompleted(now, refreshed.NotebookExecutionStatus, refreshed.DetectedAccelerator, refreshed.OutputArtifactsSummary);
        }
        else
        {
            op.TransitionTo(refreshed.State, now, notebookExecutionStatus: refreshed.NotebookExecutionStatus);
        }

        await repository.UpdateAsync(op, cancellationToken);

        return ApplicationResult<ProvisioningOperation>.Success(op);
    }

    /// <summary>
    /// Returns capability, billing-tier, and limitation metadata for all registered compute providers.
    /// </summary>
    public IReadOnlyList<ComputeProviderCapabilityMetadata> GetProviderCapabilities()
    {
        var registered = providerRegistry.GetRegisteredProviders().ToHashSet();
        var all = new List<ComputeProviderCapabilityMetadata>
        {
            new(
                ComputeProviderKind.GoogleColab,
                "Google Colab",
                "FreeQuotaLimited",
                "InteractiveNotebook",
                SupportsLiveInferenceEndpoint: true,
                SupportsCloudflareTunnel: true,
                SupportsProgrammaticTermination: true,
                IsEphemeralRuntime: true,
                RequiresAccountAuthentication: true,
                Limitations:
                [
                    "Ephemeral runtime subject to session timeouts and dynamic GPU quota.",
                    "Does not support stop/suspend or resume; only connect, disconnect, terminate, and re-provision.",
                    "Requires Google OAuth ADC credentials stored in the encrypted Secret Store."
                ],
                SupportsConnect: true,
                SupportsDisconnect: true,
                SupportsStopSuspend: false,
                SupportsResume: false,
                SupportsArchive: true,
                AuthMode: "GoogleOAuthAdc",
                SupportedGpuTypes: ["T4", "L4", "A100", "V100"],
                SupportedTunnelModes: [TunnelMode.CloudflareQuickTunnel, TunnelMode.CloudflareNamedTunnel]),
            new(
                ComputeProviderKind.Kaggle,
                "Kaggle Notebooks",
                "FreeQuotaLimited",
                "BatchNotebook",
                SupportsLiveInferenceEndpoint: false,
                SupportsCloudflareTunnel: false,
                SupportsProgrammaticTermination: false,
                IsEphemeralRuntime: true,
                RequiresAccountAuthentication: true,
                Limitations:
                [
                    "Free-tier notebook provider subject to account GPU quota and platform capacity; no guaranteed free GPU hours.",
                    "Batch/notebook execution only: does not provide a supported persistent HTTP inference endpoint or tunnel.",
                    "Ephemeral runtime memory and filesystem; outputs are persisted under /kaggle/working.",
                    "Interactive mode requires opening and running the notebook in the Kaggle UI.",
                    "Kaggle CLI 2.2.5 does not support programmatic cancellation of a running kernel."
                ],
                SupportsConnect: false,
                SupportsDisconnect: false,
                SupportsStopSuspend: false,
                SupportsResume: false,
                SupportsArchive: true,
                AuthMode: "KaggleApiToken",
                SupportedGpuTypes: ["NvidiaTeslaT4", "NvidiaL4", "None"],
                SupportedTunnelModes: [TunnelMode.None]),
            new(
                ComputeProviderKind.RunPod,
                "RunPod",
                "PayAsYouGo",
                "DockerContainer",
                SupportsLiveInferenceEndpoint: true,
                SupportsCloudflareTunnel: true,
                SupportsProgrammaticTermination: true,
                IsEphemeralRuntime: false,
                RequiresAccountAuthentication: true,
                Limitations:
                [
                    "Billable GPU compute; terminate pods explicitly when finished.",
                    "GPU availability varies by region and demand."
                ],
                SupportsConnect: true,
                SupportsDisconnect: true,
                SupportsStopSuspend: false,
                SupportsResume: false,
                SupportsArchive: true,
                AuthMode: "BearerApiKey",
                SupportedGpuTypes: ["NVIDIA GeForce RTX 4090", "NVIDIA RTX A5000", "NVIDIA A40", "NVIDIA L40S", "NVIDIA A100 80GB PCIe"],
                SupportedTunnelModes: [TunnelMode.CloudflareQuickTunnel, TunnelMode.CloudflareNamedTunnel, TunnelMode.None]),
            new(
                ComputeProviderKind.VastAi,
                "Vast.ai",
                "PayAsYouGo",
                "DockerContainer",
                SupportsLiveInferenceEndpoint: true,
                SupportsCloudflareTunnel: true,
                SupportsProgrammaticTermination: true,
                IsEphemeralRuntime: false,
                RequiresAccountAuthentication: true,
                Limitations:
                [
                    "Marketplace hosts vary in networking, reliability, and pricing.",
                    "Billable GPU compute; terminate instances explicitly when finished."
                ],
                SupportsConnect: true,
                SupportsDisconnect: true,
                SupportsStopSuspend: false,
                SupportsResume: false,
                SupportsArchive: true,
                AuthMode: "ApiKey",
                SupportedGpuTypes: ["RTX 4090", "RTX 3090", "A100", "L40S"],
                SupportedTunnelModes: [TunnelMode.CloudflareQuickTunnel, TunnelMode.CloudflareNamedTunnel, TunnelMode.None]),
            new(
                ComputeProviderKind.LambdaCloud,
                "Lambda Cloud",
                "PayAsYouGo",
                "VirtualMachine",
                SupportsLiveInferenceEndpoint: true,
                SupportsCloudflareTunnel: true,
                SupportsProgrammaticTermination: true,
                IsEphemeralRuntime: false,
                RequiresAccountAuthentication: true,
                Limitations:
                [
                    "Provisions GPU VMs rather than native container pods; requires a registered SSH key.",
                    "Billable GPU compute; terminate VMs explicitly when finished."
                ],
                SupportsConnect: true,
                SupportsDisconnect: true,
                SupportsStopSuspend: false,
                SupportsResume: false,
                SupportsArchive: true,
                AuthMode: "BearerApiKey",
                SupportedGpuTypes: ["gpu_1x_a10", "gpu_1x_a100", "gpu_1x_h100_pcie"],
                SupportedTunnelModes: [TunnelMode.CloudflareQuickTunnel, TunnelMode.CloudflareNamedTunnel, TunnelMode.None])
        };

        return all.Where(p => registered.Contains(p.Provider)).ToArray();
    }

    /// <summary>
    /// Executes provider provisioning, reconciles state transitions, and runs authenticated readiness verification when an endpoint is available.
    /// </summary>
    private async Task<ApplicationResult<ProvisioningOperation>> ExecuteProvisioningAsync(
        ProvisioningOperation operation,
        IComputeProvider provider,
        string dockerImage,
        decimal? maxHourlyPriceUsd,
        KaggleExecutionMode? kaggleExecutionMode,
        string? kaggleKernelSlug,
        string? resolvedProfileSecret,
        string? profileMetadataJson,
        CancellationToken cancellationToken)
    {
        operation.TransitionTo(ProvisioningLifecycleState.Provisioning, timeProvider.GetUtcNow());
        await repository.UpdateAsync(operation, cancellationToken);

        var request = new ComputeProvisionRequest(
            operation.Id,
            operation.Provider,
            operation.ModelRepoId,
            operation.ModelFilename,
            operation.ModelRevision,
            operation.RequestedGpuType,
            operation.RequestedGpuCount,
            operation.RequestedVramGb,
            maxHourlyPriceUsd,
            operation.ContextSize,
            operation.GpuLayers,
            operation.TunnelMode,
            dockerImage,
            operation.NotebookSessionName,
            kaggleExecutionMode,
            kaggleKernelSlug,
            operation.ProviderProfileId,
            resolvedProfileSecret,
            profileMetadataJson);

        ComputeProvisionResult result;
        try
        {
            result = await provider.ProvisionAsync(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            operation.MarkFailed("PROVISION_CANCELED", "Provisioning operation was canceled.", timeProvider.GetUtcNow());
            await repository.UpdateAsync(operation, CancellationToken.None);
            throw;
        }
        catch (Exception)
        {
            operation.MarkFailed("PROVIDER_UNEXPECTED_ERROR", "Compute provider encountered an unexpected provisioning failure.", timeProvider.GetUtcNow());
            await repository.UpdateAsync(operation, CancellationToken.None);
            return ApplicationResult<ProvisioningOperation>.RuntimeFailed(
                $"Compute provider '{operation.Provider}' failed unexpectedly during provisioning.");
        }

        var now = timeProvider.GetUtcNow();
        if (!result.IsSuccess)
        {
            if (!string.IsNullOrWhiteSpace(result.NotebookUrl) ||
                !string.IsNullOrWhiteSpace(result.ExecutionMode) ||
                !string.IsNullOrWhiteSpace(result.DetectedAccelerator) ||
                !string.IsNullOrWhiteSpace(result.OutputArtifactsSummary))
            {
                operation.UpdateNotebookMetadata(
                    result.NotebookUrl,
                    result.ExecutionMode,
                    result.DetectedAccelerator,
                    result.OutputArtifactsSummary,
                    now);
            }

            if (!string.IsNullOrWhiteSpace(result.ProviderResourceId) ||
                !string.IsNullOrWhiteSpace(result.NotebookExecutionStatus))
            {
                operation.TransitionTo(
                    ProvisioningLifecycleState.ExecutingNotebook,
                    now,
                    providerResourceId: result.ProviderResourceId,
                    notebookExecutionStatus: result.NotebookExecutionStatus);
            }

            operation.MarkFailed(
                result.ErrorCode ?? "PROVISION_FAILED",
                result.SafeErrorMessage ?? "Compute provider failed to provision the inference instance.",
                now);
            await repository.UpdateAsync(operation, CancellationToken.None);
            return ApplicationResult<ProvisioningOperation>.Success(operation);
        }

        if (!string.IsNullOrWhiteSpace(result.NotebookUrl) ||
            !string.IsNullOrWhiteSpace(result.ExecutionMode) ||
            !string.IsNullOrWhiteSpace(result.DetectedAccelerator) ||
            !string.IsNullOrWhiteSpace(result.OutputArtifactsSummary))
        {
            operation.UpdateNotebookMetadata(
                result.NotebookUrl,
                result.ExecutionMode,
                result.DetectedAccelerator,
                result.OutputArtifactsSummary,
                now);
        }

        if (result.ResultingState == ProvisioningLifecycleState.Completed)
        {
            operation.TransitionTo(
                ProvisioningLifecycleState.ExecutingNotebook,
                now,
                providerResourceId: result.ProviderResourceId,
                notebookExecutionStatus: result.NotebookExecutionStatus);
            operation.MarkCompleted(now, result.NotebookExecutionStatus, result.DetectedAccelerator, result.OutputArtifactsSummary);
            await repository.UpdateAsync(operation, CancellationToken.None);
            return ApplicationResult<ProvisioningOperation>.Success(operation);
        }

        operation.TransitionTo(
            result.ResultingState,
            now,
            providerResourceId: result.ProviderResourceId,
            notebookExecutionStatus: result.NotebookExecutionStatus);

        if (operation.SupportsLiveInferenceEndpoint && !string.IsNullOrWhiteSpace(result.InferenceEndpoint))
        {
            operation.UpdateEndpoint(result.InferenceEndpoint, result.TunnelEndpoint, now);

            // Validate readiness (never treat endpoint existence alone as Ready).
            var health = await healthChecker.CheckInstanceAsync(operation, result.NotebookExecutionStatus, cancellationToken);
            if (health.SmokeTestSucceeded && health.ModelsEndpointSucceeded)
            {
                operation.MarkReady(timeProvider.GetUtcNow(), result.NotebookExecutionStatus);
            }
            else if (result.ResultingState == ProvisioningLifecycleState.Ready)
            {
                operation.MarkUnhealthy(
                    "INFERENCE_READINESS_FAILED",
                    health.LastFailureDetails ?? "Endpoint did not pass authenticated inference readiness checks.",
                    timeProvider.GetUtcNow(),
                    notebookExecutionStatus: result.NotebookExecutionStatus);
            }
        }

        await repository.UpdateAsync(operation, CancellationToken.None);
        return ApplicationResult<ProvisioningOperation>.Success(operation);
    }

    /// <summary>
    /// Evaluates one instance independently, catching provider or network failures without interrupting sibling checks.
    /// </summary>
    private async Task<InferenceInstanceHealthReport> EvaluateSingleInstanceHealthAsync(
        ProvisioningOperation instance,
        CancellationToken cancellationToken)
    {
        string? notebookStatus = instance.NotebookExecutionStatus;

        if (instance.Provider == ComputeProviderKind.Kaggle)
        {
            var kaggleProvider = providerRegistry.GetProvider(ComputeProviderKind.Kaggle);
            if (kaggleProvider is not null)
            {
                try
                {
                    var status = await kaggleProvider.GetStatusAsync(instance, cancellationToken);
                    notebookStatus = status.NotebookExecutionStatus ?? notebookStatus;
                    var nowKaggle = timeProvider.GetUtcNow();
                    if (!string.IsNullOrWhiteSpace(status.NotebookUrl) ||
                        !string.IsNullOrWhiteSpace(status.DetectedAccelerator) ||
                        !string.IsNullOrWhiteSpace(status.OutputArtifactsSummary))
                    {
                        instance.UpdateNotebookMetadata(
                            status.NotebookUrl,
                            instance.ExecutionMode,
                            status.DetectedAccelerator,
                            status.OutputArtifactsSummary,
                            nowKaggle);
                    }

                    if (status.State == ProvisioningLifecycleState.Completed)
                    {
                        instance.MarkCompleted(nowKaggle, notebookStatus, status.DetectedAccelerator, status.OutputArtifactsSummary);
                    }
                    else
                    {
                        instance.TransitionTo(status.State, nowKaggle, notebookExecutionStatus: notebookStatus);
                    }

                    await repository.UpdateAsync(instance, CancellationToken.None);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    notebookStatus = "Unavailable";
                }
            }

            return new InferenceInstanceHealthReport(
                instance.Id,
                instance.Provider,
                instance.ProviderResourceId,
                instance.DetectedAccelerator ?? instance.RequestedGpuType,
                instance.ModelRepoId,
                instance.ModelFilename,
                notebookStatus,
                ModelAvailable: !string.IsNullOrWhiteSpace(instance.OutputArtifactsSummary),
                RuntimeStatus: $"BatchNotebook ({notebookStatus ?? instance.State.ToString()})",
                EndpointAvailable: false,
                TunnelStatus: "NotSupported",
                AuthenticationStatus: "CliTokenManaged",
                ModelsEndpointSucceeded: false,
                IdentifiedModelId: null,
                SmokeTestSucceeded: false,
                LatencyMilliseconds: null,
                LastSuccessfulCheckAtUtc: instance.CompletedAtUtc,
                LastFailureDetails: "Kaggle Notebooks is a batch notebook execution provider and does not expose a live OpenAI-compatible HTTP inference endpoint.",
                OperationalState: instance.State);
        }

        if (instance.Provider == ComputeProviderKind.GoogleColab)
        {
            var colabProvider = providerRegistry.GetProvider(ComputeProviderKind.GoogleColab);
            if (colabProvider is not null)
            {
                try
                {
                    var status = await colabProvider.GetStatusAsync(instance, cancellationToken);
                    notebookStatus = status.NotebookExecutionStatus ?? notebookStatus;
                    if (!string.IsNullOrWhiteSpace(status.InferenceEndpoint) &&
                        !string.Equals(status.InferenceEndpoint, instance.InferenceEndpoint, StringComparison.OrdinalIgnoreCase))
                    {
                        instance.UpdateEndpoint(status.InferenceEndpoint, status.TunnelEndpoint, timeProvider.GetUtcNow());
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    notebookStatus = "Disconnected";
                }
            }
        }

        var report = await healthChecker.CheckInstanceAsync(instance, notebookStatus, cancellationToken);

        var now = timeProvider.GetUtcNow();
        if (report.SmokeTestSucceeded && report.ModelsEndpointSucceeded)
        {
            instance.MarkReady(now, notebookStatus);
        }
        else if (instance.State is ProvisioningLifecycleState.Ready or ProvisioningLifecycleState.Unhealthy)
        {
            instance.MarkUnhealthy(
                "INFERENCE_HEALTH_FAILED",
                report.LastFailureDetails ?? "Inference endpoint health check failed.",
                now,
                markEndpointStale: !report.EndpointAvailable,
                notebookExecutionStatus: notebookStatus);
        }

        await repository.UpdateAsync(instance, CancellationToken.None);
        return report;
    }

    /// <summary>
    /// Validates incoming provisioning request parameters before persisting or calling providers.
    /// </summary>
    private static List<WorkflowValidationError> ValidateCommand(ProvisionInferenceCommand command)
    {
        var errors = new List<WorkflowValidationError>();

        if (!Enum.IsDefined(command.Provider))
        {
            errors.Add(new WorkflowValidationError("PROVISION_PROVIDER_INVALID", "provider", "Unsupported compute provider."));
        }

        if (!Enum.IsDefined(command.TunnelMode))
        {
            errors.Add(new WorkflowValidationError("PROVISION_TUNNEL_INVALID", "tunnelMode", "Unsupported tunnel mode."));
        }

        if (command.GpuCount < 0 || command.GpuCount > 16)
        {
            errors.Add(new WorkflowValidationError("PROVISION_GPU_COUNT_INVALID", "gpuCount", "gpuCount must be between 0 and 16."));
        }

        if (command.ContextSize.HasValue && (command.ContextSize.Value < 256 || command.ContextSize.Value > 131_072))
        {
            errors.Add(new WorkflowValidationError("PROVISION_CONTEXT_INVALID", "contextSize", "contextSize must be between 256 and 131072."));
        }

        if (command.MinVramGb.HasValue && (command.MinVramGb.Value < 1 || command.MinVramGb.Value > 1024))
        {
            errors.Add(new WorkflowValidationError("PROVISION_VRAM_INVALID", "minVramGb", "minVramGb must be between 1 and 1024."));
        }

        if (command.MaxHourlyPriceUsd.HasValue && command.MaxHourlyPriceUsd.Value <= 0)
        {
            errors.Add(new WorkflowValidationError("PROVISION_PRICE_INVALID", "maxHourlyPriceUsd", "maxHourlyPriceUsd must be positive."));
        }

        if (command.Provider == ComputeProviderKind.Kaggle &&
            command.TunnelMode is TunnelMode.CloudflareQuickTunnel or TunnelMode.CloudflareNamedTunnel)
        {
            errors.Add(new WorkflowValidationError(
                "KAGGLE_TUNNEL_NOT_SUPPORTED",
                "tunnelMode",
                "Kaggle Notebooks does not permit Cloudflare Tunnel or persistent inbound HTTP endpoints. Set tunnelMode to None."));
        }

        if (command.KaggleExecutionMode.HasValue && !Enum.IsDefined(command.KaggleExecutionMode.Value))
        {
            errors.Add(new WorkflowValidationError(
                "KAGGLE_EXECUTION_MODE_INVALID",
                "kaggleExecutionMode",
                "Unsupported Kaggle execution mode. Expected Interactive or Programmatic."));
        }

        return errors;
    }

    /// <summary>
    /// Resolves the configured default GPU model identifier for a provider.
    /// </summary>
    private string ResolveDefaultGpu(ComputeProviderKind provider)
    {
        return provider switch
        {
            ComputeProviderKind.GoogleColab => options.Colab.DefaultGpuType,
            ComputeProviderKind.Kaggle => options.Kaggle.DefaultAccelerator,
            ComputeProviderKind.RunPod => options.RunPod.DefaultGpuTypeId,
            ComputeProviderKind.LambdaCloud => options.LambdaCloud.DefaultInstanceTypeName,
            _ => "RTX 4090"
        };
    }

    /// <summary>
    /// Resolves the explicit Kaggle execution mode from command override or configured default without silently switching modes.
    /// </summary>
    private KaggleExecutionMode ResolveKaggleExecutionMode(KaggleExecutionMode? requested)
    {
        if (requested.HasValue)
        {
            return requested.Value;
        }

        return Enum.TryParse<KaggleExecutionMode>(options.Kaggle.DefaultExecutionMode, ignoreCase: true, out var parsed)
            ? parsed
            : KaggleExecutionMode.Programmatic;
    }
}
