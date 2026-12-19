using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Ports;

/// <summary>
/// Performs bounded, authenticated readiness verification (<c>/v1/models</c> + real generation smoke test)
/// against a provisioned or configured inference endpoint without exposing credentials.
/// </summary>
public interface IInferenceEndpointHealthChecker
{
    /// <summary>
    /// Evaluates endpoint availability, authentication, model identification, tunnel connectivity,
    /// and a bounded <c>/v1/chat/completions</c> smoke test for a single inference instance.
    /// </summary>
    Task<InferenceInstanceHealthReport> CheckInstanceAsync(
        ProvisioningOperation operation,
        string? notebookStatusOverride = null,
        CancellationToken cancellationToken = default);
}
