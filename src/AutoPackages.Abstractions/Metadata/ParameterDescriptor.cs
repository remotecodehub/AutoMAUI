namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Describes an input parameter for an action node.
/// </summary>
/// <param name="Name">The parameter name / port identifier.</param>
/// <param name="Type">The public type descriptor of the parameter.</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Description of the parameter.</param>
/// <param name="IsRequired">Whether the parameter is required.</param>
/// <param name="DefaultValue">Default value when omitted.</param>
public sealed record ParameterDescriptor(
    string Name,
    PublicTypeDescriptor Type,
    string? DisplayName = null,
    string? Description = null,
    bool IsRequired = true,
    object? DefaultValue = null);

