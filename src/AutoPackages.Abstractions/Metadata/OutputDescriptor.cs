namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Describes an output port or return value of an action node.
/// </summary>
/// <param name="Id">Unique identifier of the output port (default is "result").</param>
/// <param name="Type">The public type descriptor of the output.</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Description of the output.</param>
public sealed record OutputDescriptor(
    string Id,
    PublicTypeDescriptor Type,
    string? DisplayName = null,
    string? Description = null);

