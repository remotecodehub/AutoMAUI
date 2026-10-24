using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Describes a single property or field within a <see cref="StructuredTypeDescriptor"/> (Issue #10).
/// </summary>
public sealed record StructuredTypePropertyDescriptor
{
    /// <summary>
    /// Stable property name (e.g. <c>"invoiceNumber"</c>, <c>"lineItems"</c>).
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Type descriptor of the property (primitive, collection, or nested structured type), including nullability.
    /// </summary>
    public AutomationTypeDescriptor Type { get; init; } = AutomationTypeDescriptor.String;

    /// <summary>
    /// Indicates whether the property is required to be present on instances of the structured type.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool IsRequired { get; init; } = true;

    /// <summary>
    /// Optional human-readable display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Optional human-readable description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Optional default value representation (when optional or evolved).
    /// </summary>
    public object? DefaultValue { get; init; }

    /// <summary>Initializes an empty property descriptor for deserialization.</summary>
    public StructuredTypePropertyDescriptor() { }

    /// <summary>Initializes a structured type property descriptor.</summary>
    public StructuredTypePropertyDescriptor(
        string name,
        AutomationTypeDescriptor type,
        bool isRequired = true,
        string? displayName = null,
        string? description = null,
        object? defaultValue = null)
    {
        Name = name;
        Type = type;
        IsRequired = isRequired;
        DisplayName = displayName;
        Description = description;
        DefaultValue = defaultValue;
    }
}

/// <summary>
/// Declarative, platform-independent schema descriptor for a structured or custom value type
/// exposed by a third-party service plugin or automation schema (Issue #10).
/// </summary>
/// <remarks>
/// <para>
/// Does not depend on CLR <see cref="System.Type"/>, reflection, or loaded plugin assemblies.
/// Canonical identity is formed by <c>service/&lt;serviceId&gt;/&lt;typeName&gt;</c> (stored in <see cref="TypeId"/>).
/// </para>
/// </remarks>
public sealed record StructuredTypeDescriptor
{
    /// <summary>
    /// Canonical structured type identifier (<c>service/&lt;serviceId&gt;/&lt;typeName&gt;</c>).
    /// </summary>
    public string TypeId { get; init; } = string.Empty;

    /// <summary>
    /// Stable identifier of the owning service package (e.g. <c>"Acme.AutoSharp.Services.Pdf"</c>).
    /// </summary>
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>
    /// Local type identifier within the owning service (e.g. <c>"InvoiceRecord"</c>).
    /// </summary>
    public string TypeName { get; init; } = string.Empty;

    /// <summary>
    /// Schema version of this structured type formatted as <c>&lt;major&gt;.&lt;minor&gt;</c> (defaults to <c>"1.0"</c>).
    /// </summary>
    public string SchemaVersion { get; init; } = "1.0";

    /// <summary>
    /// Optional human-readable display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Optional human-readable description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Declared properties/fields composing this structured type.
    /// </summary>
    public IReadOnlyList<StructuredTypePropertyDescriptor> Properties { get; init; } = Array.Empty<StructuredTypePropertyDescriptor>();

    /// <summary>
    /// Optional extensible string metadata associated with this type.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    /// <summary>Initializes an empty structured type descriptor for deserialization.</summary>
    public StructuredTypeDescriptor() { }

    /// <summary>Initializes a structured type descriptor with canonical identity.</summary>
    public StructuredTypeDescriptor(
        string serviceId,
        string typeName,
        string schemaVersion = "1.0",
        IReadOnlyList<StructuredTypePropertyDescriptor>? properties = null,
        string? displayName = null,
        string? description = null,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        ServiceId = serviceId?.Trim() ?? string.Empty;
        TypeName = typeName?.Trim() ?? string.Empty;
        TypeId = !string.IsNullOrWhiteSpace(ServiceId) && !string.IsNullOrWhiteSpace(TypeName) &&
                 AutomationTypeIdentifiers.IsValidIdentifierSegment(ServiceId) &&
                 AutomationTypeIdentifiers.IsValidIdentifierSegment(TypeName)
            ? AutomationTypeIdentifiers.FormatStructuredIdentifier(ServiceId, TypeName)
            : $"{AutomationTypeIdentifiers.ServiceTypePrefix}{ServiceId}/{TypeName}";
        SchemaVersion = schemaVersion;
        Properties = properties ?? Array.Empty<StructuredTypePropertyDescriptor>();
        DisplayName = displayName;
        Description = description;
        Metadata = metadata;
    }

    /// <summary>
    /// Creates an <see cref="AutomationTypeDescriptor"/> referencing this structured type.
    /// </summary>
    public AutomationTypeDescriptor ToTypeDescriptor(bool isNullable = false) =>
        new()
        {
            TypeId = TypeId,
            Kind = AutomationTypeKind.Structured,
            IsNullable = isNullable,
            ServiceId = ServiceId,
            TypeName = TypeName,
            SchemaVersion = SchemaVersion
        };
}

