namespace AutoSerialization;

/// <summary>
/// References a property exposed by a service or the automation domain.
/// Preserves the stable identity metadata so that the type system (Issue #10) and runtime (Issue #13)
/// can resolve the property value without requiring an assembly to be loaded during graph validation.
/// </summary>
/// <remarks>
/// This model does not implement assignability, type inference, nullability semantics, or value evaluation.
/// Those behaviors belong to Issues #10 and #11 respectively.
/// </remarks>
public sealed record GraphPropertyReference
{
    /// <summary>
    /// Stable package/service identifier that owns this property (e.g. "Acme.AutoSharp.Services.Pdf").
    /// May be null for built-in or automation-domain properties not owned by a service package.
    /// </summary>
    public string? ServiceId { get; init; }

    /// <summary>
    /// Optional capability/category identifier within the service (e.g. "DocumentProcessing").
    /// </summary>
    public string? CapabilityId { get; init; }

    /// <summary>
    /// Stable property identifier as declared by the service package author (e.g. "OutputPath").
    /// </summary>
    public string PropertyId { get; init; } = string.Empty;

    /// <summary>
    /// Optional declared type hint for the property, preserved as a raw string token.
    /// The type system (Issue #10) is responsible for interpreting and validating this token.
    /// </summary>
    public string? TypeHint { get; init; }

    /// <summary>Initializes an empty property reference.</summary>
    public GraphPropertyReference() { }

    /// <summary>Initializes a property reference with the given stable identifiers.</summary>
    public GraphPropertyReference(string propertyId, string? serviceId = null, string? capabilityId = null, string? typeHint = null)
    {
        PropertyId = propertyId;
        ServiceId = serviceId;
        CapabilityId = capabilityId;
        TypeHint = typeHint;
    }
}

