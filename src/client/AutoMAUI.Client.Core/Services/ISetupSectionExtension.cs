namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Extension point allowing future stages (such as Stage 05 custom action packages and manifest discovery)
/// to register additional informational or interactive setup sections in the initial setup wizard.
/// </summary>
public interface ISetupSectionExtension
{
    /// <summary>Gets the stable unique identifier for this setup section.</summary>
    string SectionId { get; }

    /// <summary>Gets the display title shown in the setup wizard.</summary>
    string Title { get; }

    /// <summary>Gets a concise description of what this section configures.</summary>
    string Description { get; }

    /// <summary>Gets a value indicating whether this section is active in the current client stage.</summary>
    bool IsEnabled { get; }

    /// <summary>Gets the planned roadmap stage label when <see cref="IsEnabled"/> is <see langword="false"/>.</summary>
    string? PlannedStageLabel { get; }
}
