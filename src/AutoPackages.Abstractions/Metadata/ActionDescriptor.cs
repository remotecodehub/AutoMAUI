namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Describes an invocable action node provided by an AutoSharp service plugin.
/// </summary>
/// <param name="Id">Unique identifier of the action within the service (e.g. "format-text").</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Description of what the action performs.</param>
/// <param name="Parameters">Input parameters for the action.</param>
/// <param name="Output">Output port descriptor if the action returns a value.</param>
/// <param name="RequiredCapabilities">Capabilities required to invoke this action.</param>
public sealed record ActionDescriptor(
    string Id,
    string? DisplayName = null,
    string? Description = null,
    IReadOnlyList<ParameterDescriptor>? Parameters = null,
    OutputDescriptor? Output = null,
    IReadOnlyList<string>? RequiredCapabilities = null);

