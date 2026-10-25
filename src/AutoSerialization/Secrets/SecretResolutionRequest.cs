namespace AutoSerialization.Secrets;

/// <summary>
/// Runtime request to resolve a secret through a provider.
/// </summary>
public sealed record SecretResolutionRequest
{
    /// <summary>
    /// The secret reference to resolve.
    /// </summary>
    public required SecretReference Reference { get; init; }

    /// <summary>
    /// Optional execution identifier for logging/tracing.
    /// </summary>
    public string? ExecutionId { get; init; }

    /// <summary>
    /// Optional executing graph/script node identifier.
    /// </summary>
    public string? NodeId { get; init; }

    /// <summary>
    /// Optional automation package identifier.
    /// </summary>
    public string? AutomationId { get; init; }
}
