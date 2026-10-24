namespace AutoSerialization;

/// <summary>
/// References a service capability and action declared by a service package.
/// </summary>
public sealed record ScriptServiceReference
{
    /// <summary>
    /// Package or service identifier (e.g. "Acme.AutoSharp.Services.Pdf").
    /// </summary>
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>
    /// Action method identifier within the service (e.g. "ExtractText").
    /// </summary>
    public string ActionId { get; init; } = string.Empty;

    /// <summary>
    /// Optional capability category or group (e.g. "DocumentProcessing").
    /// </summary>
    public string? CapabilityId { get; init; }

    /// <summary>
    /// Creates a service reference with the given service and action identifiers.
    /// </summary>
    public ScriptServiceReference() { }

    /// <summary>
    /// Initializes a service reference with specified service and action IDs.
    /// </summary>
    public ScriptServiceReference(string serviceId, string actionId, string? capabilityId = null)
    {
        ServiceId = serviceId;
        ActionId = actionId;
        CapabilityId = capabilityId;
    }
}

