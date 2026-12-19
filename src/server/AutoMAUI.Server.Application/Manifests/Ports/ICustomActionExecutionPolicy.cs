using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Ports;

/// <summary>
/// Application port evaluating whether a manifest-backed custom action has an installed implementation,
/// an explicitly supported execution adapter, and Server execution policy authorization.
/// </summary>
public interface ICustomActionExecutionPolicy
{
    /// <summary>
    /// Evaluates execution readiness for a specific manifest version and custom action without loading or executing code.
    /// </summary>
    /// <param name="registration">The owning manifest registration.</param>
    /// <param name="version">The immutable manifest version.</param>
    /// <param name="action">The custom action descriptor.</param>
    /// <returns>A <see cref="CustomActionExecutionReadiness"/> distinguishing registration, installation, adapter, and authorization gates.</returns>
    CustomActionExecutionReadiness Evaluate(
        CustomActionManifestRegistration registration,
        RegisteredManifestVersion version,
        ManifestActionDescriptor action);
}
