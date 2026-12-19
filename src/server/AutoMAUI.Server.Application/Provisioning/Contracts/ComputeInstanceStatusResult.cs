using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Status snapshot returned by an <see cref="Ports.IComputeProvider"/> when querying an existing compute resource or Colab session.
/// </summary>
/// <param name="IsReachable">Whether the provider API or CLI could be queried successfully.</param>
/// <param name="State">The mapped lifecycle state.</param>
/// <param name="InferenceEndpoint">The currently reported inference endpoint, if available.</param>
/// <param name="TunnelEndpoint">The currently reported tunnel endpoint, if available.</param>
/// <param name="NotebookExecutionStatus">Colab-specific notebook/session status (e.g. Connected, Executing, Disconnected), if applicable.</param>
/// <param name="SafeDiagnosticMessage">Safe diagnostic summary without credentials.</param>
/// <param name="NotebookUrl">Viewer URL for notebook-based workloads, if applicable.</param>
/// <param name="DetectedAccelerator">Actual accelerator detected during execution, if available.</param>
/// <param name="OutputArtifactsSummary">Safe non-secret summary of downloaded notebook outputs, if available.</param>
public sealed record ComputeInstanceStatusResult(
    bool IsReachable,
    ProvisioningLifecycleState State,
    string? InferenceEndpoint = null,
    string? TunnelEndpoint = null,
    string? NotebookExecutionStatus = null,
    string? SafeDiagnosticMessage = null,
    string? NotebookUrl = null,
    string? DetectedAccelerator = null,
    string? OutputArtifactsSummary = null);
