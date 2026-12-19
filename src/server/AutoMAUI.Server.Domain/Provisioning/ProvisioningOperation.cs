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
        bool isStaleEndpoint)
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
    /// Gets a value indicating whether this instance is currently active (neither failed nor terminated).
    /// </summary>
    public bool IsActive => State is not (ProvisioningLifecycleState.Failed or ProvisioningLifecycleState.Terminated);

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
        DateTimeOffset utcNow)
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

        var role = provider == ComputeProviderKind.GoogleColab ? "notebook" : "inference";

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
            isStaleEndpoint: false);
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
        bool isStaleEndpoint)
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
            isStaleEndpoint);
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
    /// Marks the instance as <see cref="ProvisioningLifecycleState.Ready"/> following verified inference readiness.
    /// </summary>
    public void MarkReady(DateTimeOffset utcNow, string? notebookExecutionStatus = null)
    {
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
    /// Marks the provisioning operation as <see cref="ProvisioningLifecycleState.Failed"/> with safe diagnostic details.
    /// </summary>
    public void MarkFailed(string errorCode, string safeMessage, DateTimeOffset utcNow)
    {
        State = ProvisioningLifecycleState.Failed;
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
        TerminatedAtUtc = utcNow;
        IsStaleEndpoint = true;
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
