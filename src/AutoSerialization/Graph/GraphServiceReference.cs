using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// References a service, capability, and method/action declared by an AutoSharp service package.
/// Provides the stable domain identifiers needed to locate the invocation target without loading assemblies.
/// </summary>
/// <remarks>
/// Identifiers are defined by the service package author via the public SDK (Issue #17) and are
/// independent of: assembly-qualified type names, C# reflection objects, UI component IDs,
/// Cytoscape element IDs, DOM identifiers, or runtime-generated keys.
/// </remarks>
public sealed record GraphServiceReference
{
    /// <summary>
    /// Stable package/service identifier (e.g. "Acme.AutoSharp.Services.Pdf").
    /// Corresponds to the NuGet package ID declared in the automation manifest dependencies.
    /// </summary>
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>
    /// Optional capability/category identifier within the service (e.g. "DocumentProcessing").
    /// When absent, the method is resolved directly against the service root.
    /// </summary>
    public string? CapabilityId { get; init; }

    /// <summary>
    /// Action or method identifier within the service or capability (e.g. "ExtractText").
    /// </summary>
    public string ActionId { get; init; } = string.Empty;

    /// <summary>Initializes an empty service reference.</summary>
    public GraphServiceReference() { }

    /// <summary>Initializes a service reference with the given stable identifiers.</summary>
    public GraphServiceReference(string serviceId, string actionId, string? capabilityId = null)
    {
        ServiceId = serviceId;
        ActionId = actionId;
        CapabilityId = capabilityId;
    }
}

