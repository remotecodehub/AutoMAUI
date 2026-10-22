namespace AutoSerialization;

/// <summary>
/// Declares an environment variable dependency or configuration required by an automation.
/// </summary>
public sealed record AutomationEnvironmentVariableDeclaration
{
    /// <summary>
    /// Environment variable name (e.g. "ERP_ENDPOINT_URL").
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Optional description of the environment variable.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the environment variable must be present at runtime.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Optional default fallback value if the environment variable is unset.
    /// </summary>
    public string? DefaultValue { get; init; }
}

