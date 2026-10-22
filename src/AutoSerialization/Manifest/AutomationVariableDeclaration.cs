namespace AutoSerialization;

/// <summary>
/// Declares a typed variable used in automation workflows.
/// </summary>
public sealed record AutomationVariableDeclaration
{
    /// <summary>
    /// The variable identifier name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Type of the variable (e.g. "string", "int", "bool", "object"). Default is "string".
    /// </summary>
    public string Type { get; init; } = "string";

    /// <summary>
    /// Optional default or initial value for the variable.
    /// </summary>
    public object? DefaultValue { get; init; }

    /// <summary>
    /// Optional description of the variable.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the variable must be explicitly provided at runtime if no default is present.
    /// </summary>
    public bool Required { get; init; }
}

