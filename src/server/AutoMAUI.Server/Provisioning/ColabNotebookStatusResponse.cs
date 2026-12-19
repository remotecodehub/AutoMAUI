using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// HTTP response DTO reporting Google Colab notebook session and execution status without exposing credentials.
/// </summary>
public sealed record ColabNotebookStatusResponse(
    Guid InstanceId,
    bool IsReachable,
    ProvisioningLifecycleState State,
    string? InferenceEndpoint,
    string? TunnelEndpoint,
    string? NotebookExecutionStatus,
    string? DiagnosticMessage);
