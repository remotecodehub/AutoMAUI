namespace AutoSerialization;

/// <summary>
/// Execution settings and runner configuration declared by an automation manifest.
/// </summary>
public sealed record AutomationExecutionSettings
{
    /// <summary>
    /// Overall execution timeout in seconds.
    /// </summary>
    public int? TimeoutSeconds { get; init; }

    /// <summary>
    /// Recommended or required target framework (e.g. "net10.0").
    /// </summary>
    public string? TargetFramework { get; init; }

    /// <summary>
    /// Maximum concurrency allowed during execution.
    /// </summary>
    public int? Concurrency { get; init; }

    /// <summary>
    /// Additional custom execution settings.
    /// </summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}

