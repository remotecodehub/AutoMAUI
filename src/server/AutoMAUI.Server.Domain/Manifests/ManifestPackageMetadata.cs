namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes the declarative package identity, distribution model, integrity, and entrypoint metadata of a custom manifest.
/// </summary>
/// <param name="PackageId">The stable package identifier.</param>
/// <param name="Version">The SemVer 2.0.0 package version.</param>
/// <param name="DistributionType">The package distribution type (e.g. dotnet-nuget, dotnet-tool, dnx-tool, cli-tool).</param>
/// <param name="Runtime">The required implementation runtime identifier.</param>
/// <param name="ImplementationLanguage">Optional implementation programming language.</param>
/// <param name="ExecutionTarget">The primary execution target.</param>
/// <param name="SupportedPlatforms">The declared supported host platforms.</param>
/// <param name="RequiredRuntimeVersion">Optional required runtime version string.</param>
/// <param name="SourceUrl">Optional metadata-only package source URL (never fetched by registration).</param>
/// <param name="Sha256">The lowercase 64-character SHA-256 artifact digest metadata.</param>
/// <param name="PublisherSignature">Optional publisher signature metadata.</param>
/// <param name="EntrypointKind">The declared entrypoint kind.</param>
/// <param name="EntrypointTarget">The declared entrypoint target.</param>
/// <param name="ToolCommand">Optional CLI or .NET tool command name.</param>
/// <param name="RequiresUserApprovalToInstall">Whether installation requires explicit user approval.</param>
public sealed record ManifestPackageMetadata(
    string PackageId,
    string Version,
    string DistributionType,
    string Runtime,
    string? ImplementationLanguage,
    string ExecutionTarget,
    IReadOnlyList<string> SupportedPlatforms,
    string? RequiredRuntimeVersion,
    string? SourceUrl,
    string Sha256,
    string? PublisherSignature,
    string EntrypointKind,
    string EntrypointTarget,
    string? ToolCommand,
    bool RequiresUserApprovalToInstall);
