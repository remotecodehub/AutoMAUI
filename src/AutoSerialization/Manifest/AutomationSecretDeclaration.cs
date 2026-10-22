namespace AutoSerialization;

/// <summary>
/// Declares a secret required by the automation, without storing credentials or secret values.
/// Secret values are resolved at runtime by secret providers.
/// </summary>
public sealed record AutomationSecretDeclaration
{
    /// <summary>
    /// Identifier or logical name of the secret in the automation.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Optional human-readable description of what this secret is used for.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the secret must be provided for the automation to run.
    /// </summary>
    public bool Required { get; init; } = true;

    /// <summary>
    /// Optional reference key or alias used to lookup the secret in an external vault.
    /// </summary>
    public string? Reference { get; init; }
}

