namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Root descriptor completely describing a public AutoSharp service plugin, its metadata,
/// capabilities, action nodes, and configurable properties.
/// </summary>
/// <param name="Id">Stable unique identifier of the service.</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Descriptive summary of the service.</param>
/// <param name="Version">Implementation version of the service plugin package.</param>
/// <param name="ContractVersion">Contract version targeted by the service (defaults to current).</param>
/// <param name="Capabilities">Declared capabilities.</param>
/// <param name="Actions">Exposed action nodes.</param>
/// <param name="Properties">Configurable properties.</param>
/// <param name="Metadata">Arbitrary additional string metadata.</param>
public sealed record ServiceDescriptor(
    string Id,
    string? DisplayName = null,
    string? Description = null,
    string? Version = null,
    string ContractVersion = ServiceContractVersion.Current,
    IReadOnlyList<CapabilityDescriptor>? Capabilities = null,
    IReadOnlyList<ActionDescriptor>? Actions = null,
    IReadOnlyList<PropertyDescriptor>? Properties = null,
    IReadOnlyDictionary<string, string>? Metadata = null);

