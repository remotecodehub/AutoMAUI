namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity for append-only, secret-free security audit events.
/// </summary>
internal sealed class SecurityAuditEntity
{
    /// <summary>
    /// Gets or sets the unique audit entry identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the canonical event type identifier.
    /// </summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the actor user ID or identifier, if authenticated.
    /// </summary>
    public string? ActorUserId { get; set; }

    /// <summary>
    /// Gets or sets the target resource identifier, if applicable.
    /// </summary>
    public string? TargetId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the action succeeded.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets a safe, non-secret diagnostic summary.
    /// </summary>
    public string Details { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional client IP address.
    /// </summary>
    public string? IpAddress { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the event occurred.
    /// </summary>
    public DateTimeOffset OccurredAtUtc { get; set; }
}
