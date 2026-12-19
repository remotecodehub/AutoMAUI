using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Represents the result of resolving a custom action identifier from the manifest registry.
/// </summary>
/// <param name="Registration">The owning manifest registration.</param>
/// <param name="Version">The matched immutable manifest version.</param>
/// <param name="Action">The matched action descriptor.</param>
public sealed record CustomActionLookupResult(
    CustomActionManifestRegistration Registration,
    RegisteredManifestVersion Version,
    ManifestActionDescriptor Action);
