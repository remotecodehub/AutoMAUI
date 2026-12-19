namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity recording an auditable lifecycle operation on a custom action manifest registration.
/// </summary>
internal sealed class CustomManifestAuditEntity
{
    /// <summary>
    /// Gets or sets the audit entry primary key.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the owning registration identifier.
    /// </summary>
    public Guid RegistrationId { get; set; }

    /// <summary>
    /// Gets or sets the stable manifest identifier.
    /// </summary>
    public string ManifestId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the normalized owner/tenant scope.
    /// </summary>
    public string OwnerScope { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the lifecycle action name.
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional manifest version affected.
    /// </summary>
    public string? Version { get; set; }

    /// <summary>
    /// Gets or sets the actor identifier.
    /// </summary>
    public string Actor { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the UTC timestamp when the operation occurred.
    /// </summary>
    public DateTimeOffset OccurredAtUtc { get; set; }

    /// <summary>
    /// Gets or sets optional safe diagnostic summary text.
    /// </summary>
    public string? Details { get; set; }
}
