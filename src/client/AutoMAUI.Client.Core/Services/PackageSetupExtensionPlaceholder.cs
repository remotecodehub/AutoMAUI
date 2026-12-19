namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Informational future extension placeholder for Stage 05 custom action package discovery and installation.
/// Does not install packages or execute code in Stage 04.
/// </summary>
public sealed class PackageSetupExtensionPlaceholder : ISetupSectionExtension
{
    /// <inheritdoc />
    public string SectionId => "custom-action-packages";

    /// <inheritdoc />
    public string Title => "Custom Action Packages & Manifests";

    /// <inheritdoc />
    public string Description =>
        "Discover built-in manifests, verify package compatibility, review dependencies, and approve custom action package installation (planned for Stage 05).";

    /// <inheritdoc />
    public bool IsEnabled => false;

    /// <inheritdoc />
    public string? PlannedStageLabel => "Stage 05";
}
