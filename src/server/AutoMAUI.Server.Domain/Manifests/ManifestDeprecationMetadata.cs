namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes deprecation metadata declared on a custom manifest or action.
/// </summary>
/// <param name="IsDeprecated">Whether the manifest or action is deprecated.</param>
/// <param name="DeprecatedSinceVersion">Optional SemVer version since which deprecation applies.</param>
/// <param name="ReplacementActionId">Optional recommended replacement action identifier.</param>
/// <param name="RemovalTargetVersion">Optional SemVer version targeted for removal.</param>
/// <param name="Message">Optional human-readable deprecation notice.</param>
public sealed record ManifestDeprecationMetadata(
    bool IsDeprecated,
    string? DeprecatedSinceVersion,
    string? ReplacementActionId,
    string? RemovalTargetVersion,
    string? Message);
