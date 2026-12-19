namespace AutoMAUI.Server.Domain.Security;

/// <summary>
/// Represents an immutable security or administrative audit record (never containing plaintext secrets or tokens).
/// </summary>
/// <param name="Id">Unique audit record identifier.</param>
/// <param name="EventType">Machine-readable event category (e.g. <c>auth.login_failed</c>, <c>apikey.created</c>, <c>provider_profile.updated</c>).</param>
/// <param name="ActorUserId">Optional authenticated user identifier performing the action.</param>
/// <param name="TargetId">Optional logical target resource identifier.</param>
/// <param name="Succeeded">Whether the audited operation succeeded.</param>
/// <param name="Details">Secret-redacted diagnostic summary.</param>
/// <param name="IpAddress">Optional client IP address.</param>
/// <param name="OccurredAtUtc">UTC timestamp when the event occurred.</param>
public sealed record SecurityAuditEntry(
    Guid Id,
    string EventType,
    string? ActorUserId,
    string? TargetId,
    bool Succeeded,
    string Details,
    string? IpAddress,
    DateTimeOffset OccurredAtUtc)
{
    /// <summary>
    /// Creates a new <see cref="SecurityAuditEntry"/> with a generated identifier.
    /// </summary>
    public static SecurityAuditEntry Create(
        string eventType,
        string? actorUserId,
        string? targetId,
        bool succeeded,
        string details,
        string? ipAddress,
        DateTimeOffset occurredAtUtc)
    {
        return new SecurityAuditEntry(
            Guid.NewGuid(),
            eventType,
            actorUserId,
            targetId,
            succeeded,
            details,
            ipAddress,
            occurredAtUtc);
    }
}
