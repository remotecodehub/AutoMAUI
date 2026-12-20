namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity tracking a provisioned inference compute operation and its non-secret lifecycle metadata.
/// Never stores API keys, Hugging Face tokens, Colab ADC credentials, or Cloudflare tunnel tokens.
/// </summary>
internal sealed class ProvisionedInferenceInstanceEntity
{
    /// <summary>
    /// Gets or sets the unique operation / instance primary key.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the compute provider enum integer value.
    /// </summary>
    public int Provider { get; set; }

    /// <summary>
    /// Gets or sets the provider-assigned resource or Colab session identifier.
    /// </summary>
    public string? ProviderResourceId { get; set; }

    /// <summary>
    /// Gets or sets the runtime role (<c>inference</c> or <c>notebook</c>).
    /// </summary>
    public string RuntimeRole { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Hugging Face model repository identifier.
    /// </summary>
    public string ModelRepoId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the GGUF model filename.
    /// </summary>
    public string ModelFilename { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional Hugging Face model revision.
    /// </summary>
    public string? ModelRevision { get; set; }

    /// <summary>
    /// Gets or sets the requested GPU model identifier.
    /// </summary>
    public string? RequestedGpuType { get; set; }

    /// <summary>
    /// Gets or sets the requested GPU count.
    /// </summary>
    public int RequestedGpuCount { get; set; }

    /// <summary>
    /// Gets or sets the optional minimum VRAM in GB.
    /// </summary>
    public int? RequestedVramGb { get; set; }

    /// <summary>
    /// Gets or sets the configured context size.
    /// </summary>
    public int ContextSize { get; set; }

    /// <summary>
    /// Gets or sets the configured GPU layer offload count.
    /// </summary>
    public int GpuLayers { get; set; }

    /// <summary>
    /// Gets or sets the lifecycle state enum integer value.
    /// </summary>
    public int State { get; set; }

    /// <summary>
    /// Gets or sets the effective OpenAI-compatible inference base endpoint URL.
    /// </summary>
    public string? InferenceEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the tunnel mode enum integer value.
    /// </summary>
    public int TunnelMode { get; set; }

    /// <summary>
    /// Gets or sets the Cloudflare Quick Tunnel URL or Named Tunnel hostname.
    /// </summary>
    public string? TunnelEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the Colab session name when applicable.
    /// </summary>
    public string? NotebookSessionName { get; set; }

    /// <summary>
    /// Gets or sets the latest non-secret Colab notebook execution status.
    /// </summary>
    public string? NotebookExecutionStatus { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last-updated timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the last successful health check.
    /// </summary>
    public DateTimeOffset? LastHealthCheckAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the last operational error code.
    /// </summary>
    public string? LastErrorCode { get; set; }

    /// <summary>
    /// Gets or sets the last safe, secret-redacted operational error message.
    /// </summary>
    public string? LastErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets the UTC termination timestamp.
    /// </summary>
    public DateTimeOffset? TerminatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the recorded endpoint is stale.
    /// </summary>
    public bool IsStaleEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the viewer URL for notebook-based providers (distinct from <see cref="InferenceEndpoint"/>).
    /// </summary>
    public string? NotebookUrl { get; set; }

    /// <summary>
    /// Gets or sets the explicit execution mode for notebook providers (<c>Interactive</c> or <c>Programmatic</c>).
    /// </summary>
    public string? ExecutionMode { get; set; }

    /// <summary>
    /// Gets or sets the actual accelerator detected inside the notebook execution environment.
    /// </summary>
    public string? DetectedAccelerator { get; set; }

    /// <summary>
    /// Gets or sets a safe, non-secret summary of notebook output artifacts and batch smoke-test results.
    /// </summary>
    public string? OutputArtifactsSummary { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when a batch or notebook execution completed.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional multi-account provider profile identifier bound to this operation.
    /// </summary>
    public Guid? ProviderProfileId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this instance is currently selected as the primary connected inference endpoint.
    /// </summary>
    public bool IsConnected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this local historical record has been archived/removed from active views.
    /// </summary>
    public bool IsArchived { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when this local historical record was archived.
    /// </summary>
    public DateTimeOffset? ArchivedAtUtc { get; set; }
}
