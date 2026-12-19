namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Google Colab notebook session and execution status returned by <c>GET /api/v1/provision/instances/{id}/colab</c>.</summary>
public sealed record ColabNotebookStatusResponse(
    Guid InstanceId,
    bool IsReachable,
    ProvisioningLifecycleState State,
    string? InferenceEndpoint,
    string? TunnelEndpoint,
    string? NotebookExecutionStatus,
    string? DiagnosticMessage);
