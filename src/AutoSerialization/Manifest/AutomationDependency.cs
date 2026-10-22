namespace AutoSerialization;

/// <summary>
/// Declares a runtime service package dependency required by the automation.
/// </summary>
public sealed record AutomationDependency
{
    /// <summary>
    /// The unique package identifier (e.g. "MyCompany.AutoSharp.Services.Excel").
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Version or version constraint for the dependency (e.g. "1.0.0", "[1.0.0, 2.0.0)").
    /// </summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>
    /// Optional package feed URL or configured source name.
    /// Must never contain credentials.
    /// </summary>
    public string? Source { get; init; }

    /// <summary>
    /// Optional description of the service package dependency.
    /// </summary>
    public string? Description { get; init; }
}

