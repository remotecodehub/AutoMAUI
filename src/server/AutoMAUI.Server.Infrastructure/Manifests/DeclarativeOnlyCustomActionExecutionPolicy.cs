using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Stage 08 execution policy enforcing the declarative-only boundary: registering a custom action manifest
/// never installs package artifacts, loads assemblies, or authorizes execution without an explicitly supported adapter.
/// </summary>
internal sealed class DeclarativeOnlyCustomActionExecutionPolicy : ICustomActionExecutionPolicy
{
    /// <summary>
    /// Capabilities strictly prohibited by Server execution policy.
    /// </summary>
    private static readonly HashSet<string> ProhibitedCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "arbitrary-code-execution",
        "unrestricted-shell",
        "unrestricted-filesystem",
        "unrestricted-network",
        "direct-database-access"
    };

    /// <summary>
    /// Evaluates execution readiness without loading or executing any custom package code.
    /// </summary>
    /// <param name="registration">The manifest registration.</param>
    /// <param name="version">The immutable manifest version.</param>
    /// <param name="action">The custom action descriptor.</param>
    /// <returns>A <see cref="CustomActionExecutionReadiness"/> describing the active blocking gate.</returns>
    public CustomActionExecutionReadiness Evaluate(
        CustomActionManifestRegistration registration,
        RegisteredManifestVersion version,
        ManifestActionDescriptor action)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(action);

        if (registration.Status != ManifestLifecycleStatus.Active)
        {
            return new CustomActionExecutionReadiness(
                IsPackageInstalled: false,
                HasAuthorizedExecutionAdapter: false,
                IsAuthorizedByServerPolicy: false,
                BlockingCode: "workflow.manifest.inactive",
                BlockingReason: $"Manifest '{registration.ManifestId}' is '{registration.Status}' and cannot be executed.");
        }

        var prohibited = action.Capabilities.FirstOrDefault(cap => ProhibitedCapabilities.Contains(cap));
        if (prohibited is not null)
        {
            return new CustomActionExecutionReadiness(
                IsPackageInstalled: false,
                HasAuthorizedExecutionAdapter: false,
                IsAuthorizedByServerPolicy: false,
                BlockingCode: "workflow.action.capability_prohibited",
                BlockingReason: $"Action '{action.Id}' declares prohibited capability '{prohibited}'.");
        }

        // In Stage 08, no custom package implementations or external execution adapters are installed or authorized.
        return new CustomActionExecutionReadiness(
            IsPackageInstalled: false,
            HasAuthorizedExecutionAdapter: false,
            IsAuthorizedByServerPolicy: false,
            BlockingCode: "workflow.action.implementation_missing",
            BlockingReason:
                $"Action '{action.Id}' from manifest '{registration.ManifestId}@{version.Version}' is registered declaratively, " +
                $"but package '{version.Package.PackageId}@{version.Package.Version}' ({version.Package.DistributionType}) is not installed " +
                "and no authorized Elsa execution adapter is registered for it.");
    }
}
