namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Normalized searchable index row linking a custom action identifier and integration family to its registered manifest version.
/// </summary>
internal sealed class CustomManifestActionIndexEntity
{
    /// <summary>
    /// Gets or sets the primary key.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the owning manifest registration foreign key.
    /// </summary>
    public Guid RegistrationId { get; set; }

    /// <summary>
    /// Gets or sets the normalized owner/tenant scope.
    /// </summary>
    public string OwnerScope { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the normalized manifest identifier.
    /// </summary>
    public string ManifestId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SemVer 2.0.0 manifest version that declares this action.
    /// </summary>
    public string ManifestVersion { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stable custom action identifier.
    /// </summary>
    public string ActionId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the declared integration family identifier.
    /// </summary>
    public string IntegrationFamily { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the declared execution target.
    /// </summary>
    public string ExecutionTarget { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the action is marked deprecated.
    /// </summary>
    public bool IsDeprecated { get; set; }

    /// <summary>
    /// Gets or sets the navigation reference to the owning registration.
    /// </summary>
    public CustomManifestRegistrationEntity? Registration { get; set; }
}
