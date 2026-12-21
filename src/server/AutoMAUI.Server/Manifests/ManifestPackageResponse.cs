namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO describing declarative package metadata for a registered custom manifest.
/// </summary>
/// <param name="PackageId">The stable package identifier.</param>
/// <param name="Version">The SemVer 2.0.0 package version.</param>
/// <param name="DistributionType">The package distribution type.</param>
/// <param name="Runtime">The required implementation runtime.</param>
/// <param name="ExecutionTarget">The primary execution target.</param>
/// <param name="SupportedPlatforms">The declared supported host platforms.</param>
/// <param name="EntrypointKind">The declared entrypoint kind.</param>
/// <param name="EntrypointTarget">The declared entrypoint target.</param>
/// <param name="ToolCommand">Optional tool command name.</param>
/// <param name="Sha256">The SHA-256 artifact integrity metadata.</param>
public sealed record ManifestPackageResponse(
    string PackageId,
    string Version,
    string DistributionType,
    string Runtime,
    string ExecutionTarget,
    IReadOnlyList<string> SupportedPlatforms,
    string EntrypointKind,
    string EntrypointTarget,
    string? ToolCommand,
    string Sha256,
    string? ImplementationLanguage = null,
    string? RequiredRuntimeVersion = null,
    string? SourceUrl = null,
    string? PublisherSignature = null,
    bool RequiresUserApprovalToInstall = true);
