namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Aggregate root tracking an inference compute provisioning operation and its non-secret lifecycle metadata.
/// Never stores API keys, Hugging Face tokens, Colab ADC credentials, or Cloudflare tunnel tokens.
/// </summary>
public sealed class ProvisioningOperation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisioningOperation"/> class.
    /// </summary>
    private ProvisioningOperation(
        Guid id,
        ComputeProviderKind provider,
        string? providerResourceId,
        string runtimeRole,
        string modelRepoId,
        string modelFilename,
        string? modelRevision,
        string? requestedGpuType,
        int requestedGpuCount,
        int? requestedVramGb,
        int contextSize,
        int gpuLayers,
        ProvisioningLifecycleState state,
        string? inferenceEndpoint,
        TunnelMode tunnelMode,
        string? tunnelEndpoint,
        string? notebookSessionName,
        string? notebookExecutionStatus,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? lastHealthCheckAtUtc,
        string? lastErrorCode,
        string? lastErrorMessage,
        DateTimeOffset? terminatedAtUtc,
        bool isStaleEndpoint,
        string? notebookUrl = null,
        string? executionMode = null,
        string? detectedAccelerator = null,
        string? outputArtifactsSummary = null,
        DateTimeOffset? completedAtUtc = null,
        Guid? providerProfileId = null,
        bool isConnected = false,
        bool isArchived = false,
        DateTimeOffset? archivedAtUtc = null)
    {
        Id = id;
        Provider = provider;
        ProviderResourceId = providerResourceId;
        RuntimeRole = runtimeRole;
        ModelRepoId = modelRepoId;
        ModelFilename = modelFilename;
        ModelRevision = modelRevision;
        RequestedGpuType = requestedGpuType;
        RequestedGpuCount = requestedGpuCount;
        RequestedVramGb = requestedVramGb;
        ContextSize = contextSize;
        GpuLayers = gpuLayers;
        State = state;
        InferenceEndpoint = inferenceEndpoint;
        TunnelMode = tunnelMode;
        TunnelEndpoint = tunnelEndpoint;
        NotebookSessionName = notebookSessionName;
        NotebookExecutionStatus = notebookExecutionStatus;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        LastHealthCheckAtUtc = lastHealthCheckAtUtc;
        LastErrorCode = lastErrorCode;
        LastErrorMessage = lastErrorMessage;
        TerminatedAtUtc = terminatedAtUtc;
        IsStaleEndpoint = isStaleEndpoint;
        NotebookUrl = notebookUrl;
        ExecutionMode = executionMode;
        DetectedAccelerator = detectedAccelerator;
        OutputArtifactsSummary = outputArtifactsSummary;
        CompletedAtUtc = completedAtUtc;
        ProviderProfileId = providerProfileId;
        IsConnected = isConnected;
        IsArchived = isArchived;
        ArchivedAtUtc = archivedAtUtc;
    }

    /// <summary>
    /// Gets the unique provisioning operation and instance identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the compute provider hosting this inference instance.
    /// </summary>
    public ComputeProviderKind Provider { get; }

    /// <summary>
    /// Gets the provider-assigned pod, instance, or notebook session resource identifier.
    /// </summary>
    public string? ProviderResourceId { get; private set; }

    /// <summary>
    /// Gets the runtime role (<c>inference</c> or <c>notebook</c>).
    /// </summary>
    public string RuntimeRole { get; }

    /// <summary>
    /// Gets the Hugging Face model repository identifier (e.g. <c>Qwen/Qwen2.5-1.5B-Instruct-GGUF</c>).
    /// </summary>
    public string ModelRepoId { get; }

    /// <summary>
    /// Gets the GGUF model filename.
    /// </summary>
    public string ModelFilename { get; }

    /// <summary>
    /// Gets the optional Hugging Face model revision or branch.
    /// </summary>
    public string? ModelRevision { get; }

    /// <summary>
    /// Gets the requested GPU model name (e.g. <c>T4</c>, <c>RTX 4090</c>, <c>A100</c>).
    /// </summary>
    public string? RequestedGpuType { get; }

    /// <summary>
    /// Gets the requested GPU count.
    /// </summary>
    public int RequestedGpuCount { get; }

    /// <summary>
    /// Gets the optional minimum VRAM requirement in GB.
    /// </summary>
    public int? RequestedVramGb { get; }

    /// <summary>
    /// Gets the configured llama.cpp context size.
    /// </summary>
    public int ContextSize { get; }

    /// <summary>
    /// Gets the configured GPU layer offload count (<c>-1</c> for full offload).
    /// </summary>
    public int GpuLayers { get; }

    /// <summary>
    /// Gets the current provisioning lifecycle state.
    /// </summary>
    public ProvisioningLifecycleState State { get; private set; }

    /// <summary>
    /// Gets the effective OpenAI-compatible inference base endpoint URL, if discovered.
    /// </summary>
    public string? InferenceEndpoint { get; private set; }

    /// <summary>
    /// Gets the configured tunnel exposure mode.
    /// </summary>
    public TunnelMode TunnelMode { get; }

    /// <summary>
    /// Gets the Cloudflare Quick Tunnel URL or Named Tunnel public hostname, if applicable.
    /// </summary>
    public string? TunnelEndpoint { get; private set; }

    /// <summary>
    /// Gets the Google Colab session name when <see cref="Provider"/> is <see cref="ComputeProviderKind.GoogleColab"/>.
    /// </summary>
    public string? NotebookSessionName { get; private set; }

    /// <summary>
    /// Gets the latest non-secret Colab notebook execution status summary, if applicable.
    /// </summary>
    public string? NotebookExecutionStatus { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the provisioning operation was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when the operation was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp of the last successful authenticated inference health check.
    /// </summary>
    public DateTimeOffset? LastHealthCheckAtUtc { get; private set; }

    /// <summary>
    /// Gets the last machine-readable operational error code, if any.
    /// </summary>
    public string? LastErrorCode { get; private set; }

    /// <summary>
    /// Gets the last safe, secret-redacted operational error message, if any.
    /// </summary>
    public string? LastErrorMessage { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when termination completed, if terminated.
    /// </summary>
    public DateTimeOffset? TerminatedAtUtc { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the previously recorded endpoint has been superseded or marked stale.
    /// </summary>
    public bool IsStaleEndpoint { get; private set; }

    /// <summary>
    /// Gets the viewer URL for a notebook-based workload (e.g. Kaggle notebook URL).
    /// Explicitly distinct from <see cref="InferenceEndpoint"/> and never used as an OpenAI-compatible HTTP endpoint.
    /// </summary>
    public string? NotebookUrl { get; private set; }

    /// <summary>
    /// Gets the explicit execution mode for notebook-based providers (e.g. <c>Interactive</c> or <c>Programmatic</c>).
    /// </summary>
    public string? ExecutionMode { get; private set; }

    /// <summary>
    /// Gets the actual GPU/accelerator hardware detected inside the notebook execution environment, if reported.
    /// </summary>
    public string? DetectedAccelerator { get; private set; }

    /// <summary>
    /// Gets a safe, non-secret summary of output artifacts or batch smoke-test results retrieved from notebook execution.
    /// </summary>
    public string? OutputArtifactsSummary { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when a batch or notebook execution completed, if applicable.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>
    /// Gets the optional <see cref="ProviderAccountProfile.Id"/> explicitly bound to this operation for its entire lifecycle.
    /// Preserved even if the profile is later deleted.
    /// </summary>
    public Guid? ProviderProfileId { get; }

    /// <summary>
    /// Gets a value indicating whether this provider supports exposing a live HTTP inference endpoint.
    /// </summary>
    public bool SupportsLiveInferenceEndpoint => Provider != ComputeProviderKind.Kaggle;

    /// <summary>
    /// Gets a value indicating whether this instance is currently active (not failed, terminated, or completed batch execution).
    /// </summary>
    public bool IsActive => State is not (
        ProvisioningLifecycleState.Failed or
        ProvisioningLifecycleState.Terminated or
        ProvisioningLifecycleState.Completed);

    /// <summary>
    /// Creates a new provisioning operation in the <see cref="ProvisioningLifecycleState.Requested"/> state.
    /// </summary>
    public static ProvisioningOperation Create(
        ComputeProviderKind provider,
        string modelRepoId,
        string modelFilename,
        string? modelRevision,
        string? requestedGpuType,
        int requestedGpuCount,
        int? requestedVramGb,
        int contextSize,
        int gpuLayers,
        TunnelMode tunnelMode,
        string? notebookSessionName,
        DateTimeOffset utcNow,
        string? executionMode = null,
        Guid? providerProfileId = null)
    {
        if (string.IsNullOrWhiteSpace(modelRepoId))
        {
            throw new ProvisioningDomainException("Model repository identifier is required.");
        }

        if (string.IsNullOrWhiteSpace(modelFilename))
        {
            throw new ProvisioningDomainException("Model filename is required.");
        }

        if (requestedGpuCount < 0 || requestedGpuCount > 16)
        {
            throw new ProvisioningDomainException("Requested GPU count must be between 0 and 16.");
        }

        if (contextSize < 256 || contextSize > 131_072)
        {
            throw new ProvisioningDomainException("Context size must be between 256 and 131072.");
        }

        var role = provider is ComputeProviderKind.GoogleColab or ComputeProviderKind.Kaggle ? "notebook" : "inference";

        return new ProvisioningOperation(
            id: Guid.NewGuid(),
            provider: provider,
            providerResourceId: null,
            runtimeRole: role,
            modelRepoId: modelRepoId.Trim(),
            modelFilename: modelFilename.Trim(),
            modelRevision: string.IsNullOrWhiteSpace(modelRevision) ? null : modelRevision.Trim(),
            requestedGpuType: string.IsNullOrWhiteSpace(requestedGpuType) ? null : requestedGpuType.Trim(),
            requestedGpuCount: requestedGpuCount,
            requestedVramGb: requestedVramGb,
            contextSize: contextSize,
            gpuLayers: gpuLayers,
            state: ProvisioningLifecycleState.Requested,
            inferenceEndpoint: null,
            tunnelMode: tunnelMode,
            tunnelEndpoint: null,
            notebookSessionName: string.IsNullOrWhiteSpace(notebookSessionName) ? null : notebookSessionName.Trim(),
            notebookExecutionStatus: null,
            createdAtUtc: utcNow,
            updatedAtUtc: utcNow,
            lastHealthCheckAtUtc: null,
            lastErrorCode: null,
            lastErrorMessage: null,
            terminatedAtUtc: null,
            isStaleEndpoint: false,
            notebookUrl: null,
            executionMode: string.IsNullOrWhiteSpace(executionMode) ? null : executionMode.Trim(),
            detectedAccelerator: null,
            outputArtifactsSummary: null,
            completedAtUtc: null,
            providerProfileId: providerProfileId);
    }

    /// <summary>
    /// Rehydrates a persisted provisioning operation from storage.
    /// </summary>
    public static ProvisioningOperation Rehydrate(
        Guid id,
        ComputeProviderKind provider,
        string? providerResourceId,
        string runtimeRole,
        string modelRepoId,
        string modelFilename,
        string? modelRevision,
        string? requestedGpuType,
        int requestedGpuCount,
        int? requestedVramGb,
        int contextSize,
        int gpuLayers,
        ProvisioningLifecycleState state,
        string? inferenceEndpoint,
        TunnelMode tunnelMode,
        string? tunnelEndpoint,
        string? notebookSessionName,
        string? notebookExecutionStatus,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? lastHealthCheckAtUtc,
        string? lastErrorCode,
        string? lastErrorMessage,
        DateTimeOffset? terminatedAtUtc,
        bool isStaleEndpoint,
        string? notebookUrl = null,
        string? executionMode = null,
        string? detectedAccelerator = null,
        string? outputArtifactsSummary = null,
        DateTimeOffset? completedAtUtc = null,
        Guid? providerProfileId = null,
        bool isConnected = false,
        bool isArchived = false,
        DateTimeOffset? archivedAtUtc = null)
    {
        return new ProvisioningOperation(
            id,
            provider,
            providerResourceId,
            runtimeRole,
            modelRepoId,
            modelFilename,
            modelRevision,
            requestedGpuType,
            requestedGpuCount,
            requestedVramGb,
            contextSize,
            gpuLayers,
            state,
            inferenceEndpoint,
            tunnelMode,
            tunnelEndpoint,
            notebookSessionName,
            notebookExecutionStatus,
            createdAtUtc,
            updatedAtUtc,
            lastHealthCheckAtUtc,
            lastErrorCode,
            lastErrorMessage,
            terminatedAtUtc,
            isStaleEndpoint,
            notebookUrl,
            executionMode,
            detectedAccelerator,
            outputArtifactsSummary,
            completedAtUtc,
            providerProfileId,
            isConnected,
            isArchived,
            archivedAtUtc);
    }

    /// <summary>
    /// Advances the operation to an intermediate lifecycle state and optionally records provider resource or notebook metadata.
    /// </summary>
    public void TransitionTo(
        ProvisioningLifecycleState nextState,
        DateTimeOffset utcNow,
        string? providerResourceId = null,
        string? notebookExecutionStatus = null)
    {
        if (State == ProvisioningLifecycleState.Terminated && nextState != ProvisioningLifecycleState.Requested)
        {
            throw new ProvisioningDomainException("A terminated provisioning operation cannot transition to an active state.");
        }

        State = nextState;
        UpdatedAtUtc = utcNow;

        if (!string.IsNullOrWhiteSpace(providerResourceId))
        {
            ProviderResourceId = providerResourceId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(notebookExecutionStatus))
        {
            NotebookExecutionStatus = notebookExecutionStatus.Trim();
        }
    }

    /// <summary>
    /// Records a newly discovered inference endpoint and optional tunnel URL, clearing stale flags.
    /// </summary>
    public void UpdateEndpoint(
        string inferenceEndpoint,
        string? tunnelEndpoint,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(inferenceEndpoint))
        {
            throw new ProvisioningDomainException("Inference endpoint URL cannot be empty.");
        }

        InferenceEndpoint = inferenceEndpoint.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(tunnelEndpoint))
        {
            TunnelEndpoint = tunnelEndpoint.Trim().TrimEnd('/');
        }

        IsStaleEndpoint = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Updates non-secret notebook execution metadata (viewer URL, detected accelerator, output summary) without setting a live HTTP endpoint.
    /// </summary>
    public void UpdateNotebookMetadata(
        string? notebookUrl,
        string? executionMode,
        string? detectedAccelerator,
        string? outputArtifactsSummary,
        DateTimeOffset utcNow)
    {
        if (!string.IsNullOrWhiteSpace(notebookUrl))
        {
            NotebookUrl = notebookUrl.Trim();
        }

        if (!string.IsNullOrWhiteSpace(executionMode))
        {
            ExecutionMode = executionMode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(detectedAccelerator))
        {
            DetectedAccelerator = detectedAccelerator.Trim();
        }

        if (!string.IsNullOrWhiteSpace(outputArtifactsSummary))
        {
            OutputArtifactsSummary = TruncateSafeMessage(outputArtifactsSummary);
        }

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Marks a batch or notebook-only workload (such as a Kaggle kernel run) as <see cref="ProvisioningLifecycleState.Completed"/>
    /// without marking it as a ready live HTTP inference endpoint.
    /// </summary>
    public void MarkCompleted(
        DateTimeOffset utcNow,
        string? notebookExecutionStatus = null,
        string? detectedAccelerator = null,
        string? outputArtifactsSummary = null)
    {
        State = ProvisioningLifecycleState.Completed;
        CompletedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        LastErrorCode = null;
        LastErrorMessage = null;

        if (!string.IsNullOrWhiteSpace(notebookExecutionStatus))
        {
            NotebookExecutionStatus = notebookExecutionStatus.Trim();
        }

        if (!string.IsNullOrWhiteSpace(detectedAccelerator))
        {
            DetectedAccelerator = detectedAccelerator.Trim();
        }

        if (!string.IsNullOrWhiteSpace(outputArtifactsSummary))
        {
            OutputArtifactsSummary = TruncateSafeMessage(outputArtifactsSummary);
        }
    }

    /// <summary>
    /// Marks the instance as <see cref="ProvisioningLifecycleState.Ready"/> following verified inference readiness.
    /// </summary>
    public void MarkReady(DateTimeOffset utcNow, string? notebookExecutionStatus = null)
    {
        if (!SupportsLiveInferenceEndpoint)
        {
            throw new ProvisioningDomainException(
                $"Provider '{Provider}' does not support a live HTTP inference endpoint and cannot transition to Ready.");
        }

        State = ProvisioningLifecycleState.Ready;
        LastHealthCheckAtUtc = utcNow;
        LastErrorCode = null;
        LastErrorMessage = null;
        IsStaleEndpoint = false;
        UpdatedAtUtc = utcNow;

        if (!string.IsNullOrWhiteSpace(notebookExecutionStatus))
        {
            NotebookExecutionStatus = notebookExecutionStatus.Trim();
        }
    }

    /// <summary>
    /// Marks the instance as <see cref="ProvisioningLifecycleState.Unhealthy"/> with safe diagnostic metadata.
    /// </summary>
    public void MarkUnhealthy(
        string errorCode,
        string safeMessage,
        DateTimeOffset utcNow,
        bool markEndpointStale = false,
        string? notebookExecutionStatus = null)
    {
        State = ProvisioningLifecycleState.Unhealthy;
        LastErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "INFERENCE_UNHEALTHY" : errorCode.Trim();
        LastErrorMessage = TruncateSafeMessage(safeMessage);
        if (markEndpointStale)
        {
            IsStaleEndpoint = true;
        }

        if (!string.IsNullOrWhiteSpace(notebookExecutionStatus))
        {
            NotebookExecutionStatus = notebookExecutionStatus.Trim();
        }

        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Gets a value indicating whether this instance is currently connected as the authoritative active inference endpoint.
    /// </summary>
    public bool IsConnected { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this historical record has been archived/removed from the active instances view.
    /// </summary>
    public bool IsArchived { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when this record was archived, if applicable.
    /// </summary>
    public DateTimeOffset? ArchivedAtUtc { get; private set; }

    /// <summary>
    /// Marks the provisioning operation as <see cref="ProvisioningLifecycleState.Failed"/> with safe diagnostic details.
    /// </summary>
    public void MarkFailed(string errorCode, string safeMessage, DateTimeOffset utcNow)
    {
        State = ProvisioningLifecycleState.Failed;
        IsConnected = false;
        LastErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "PROVISIONING_FAILED" : errorCode.Trim();
        LastErrorMessage = TruncateSafeMessage(safeMessage);
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Marks the operation as <see cref="ProvisioningLifecycleState.Terminating"/>.
    /// </summary>
    public void MarkTerminating(DateTimeOffset utcNow)
    {
        if (State == ProvisioningLifecycleState.Terminated)
        {
            throw new ProvisioningDomainException($"Provisioning operation '{Id}' is already terminated.");
        }

        State = ProvisioningLifecycleState.Terminating;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Marks the operation as <see cref="ProvisioningLifecycleState.Terminated"/> and marks any endpoint stale.
    /// </summary>
    public void MarkTerminated(DateTimeOffset utcNow)
    {
        State = ProvisioningLifecycleState.Terminated;
        IsConnected = false;
        TerminatedAtUtc = utcNow;
        IsStaleEndpoint = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Connects this instance as the authoritative active inference endpoint.
    /// </summary>
    public void MarkConnected(DateTimeOffset utcNow)
    {
        if (!SupportsLiveInferenceEndpoint || State != ProvisioningLifecycleState.Ready || string.IsNullOrWhiteSpace(InferenceEndpoint) || IsStaleEndpoint)
        {
            throw new ProvisioningDomainException(
                $"Instance '{Id}' cannot be connected unless it is Ready with a valid, non-stale live inference endpoint.");
        }

        IsConnected = true;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Disconnects this instance locally from active inference routing without terminating the remote compute resource.
    /// </summary>
    public void MarkDisconnected(DateTimeOffset utcNow)
    {
        IsConnected = false;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Archives a local historical record while preserving audit history.
    /// </summary>
    public void MarkArchived(DateTimeOffset utcNow)
    {
        IsConnected = false;
        IsArchived = true;
        ArchivedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Resets a failed operation to <see cref="ProvisioningLifecycleState.Requested"/> for a safe explicit retry.
    /// </summary>
    public void PrepareForRetry(DateTimeOffset utcNow)
    {
        if (State != ProvisioningLifecycleState.Failed && State != ProvisioningLifecycleState.Unhealthy)
        {
            throw new ProvisioningDomainException(
                $"Only Failed or Unhealthy provisioning operations can be retried (current state: '{State}').");
        }

        State = ProvisioningLifecycleState.Requested;
        LastErrorCode = null;
        LastErrorMessage = null;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Bounds safe diagnostic messages to prevent excessive database or response payloads.
    /// </summary>
    private static string TruncateSafeMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "Operational failure occurred.";
        }

        var trimmed = message.Trim();
        return trimmed.Length <= 1024 ? trimmed : trimmed[..1024];
    }
}
