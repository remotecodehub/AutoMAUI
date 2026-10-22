namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Describes a configurable property exposed by an AutoSharp service plugin.
/// </summary>
/// <param name="Id">Unique identifier of the property.</param>
/// <param name="Type">The public type descriptor of the property.</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Description of the property.</param>
/// <param name="IsReadOnly">Whether the property is read-only.</param>
/// <param name="IsRequired">Whether the property must be set.</param>
/// <param name="DefaultValue">Default value for the property.</param>
public sealed record PropertyDescriptor(
    string Id,
    PublicTypeDescriptor Type,
    string? DisplayName = null,
    string? Description = null,
    bool IsReadOnly = false,
    bool IsRequired = false,
    object? DefaultValue = null);

