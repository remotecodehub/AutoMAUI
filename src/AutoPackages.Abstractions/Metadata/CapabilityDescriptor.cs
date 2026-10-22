namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Describes a capability declared or required by an AutoSharp service plugin.
/// </summary>
/// <param name="Id">Unique identifier of the capability (e.g. "text-transform").</param>
/// <param name="DisplayName">Human-readable display name.</param>
/// <param name="Description">Description of the capability.</param>
/// <param name="IsRequired">Whether the capability is mandatory for service execution.</param>
public sealed record CapabilityDescriptor(
    string Id,
    string? DisplayName = null,
    string? Description = null,
    bool IsRequired = true);

