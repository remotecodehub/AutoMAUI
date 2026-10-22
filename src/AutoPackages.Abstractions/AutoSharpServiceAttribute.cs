namespace AutoPackages.Abstractions;

/// <summary>
/// Explicit marker attribute identifying an assembly or class as an AutoSharp service plugin.
/// Ordinary NuGet libraries lacking this attribute are rejected as service plugins.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class AutoSharpServiceAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the unique, stable identifier of the service (e.g. "sample-text-service").
    /// </summary>
    public string? ServiceId { get; set; }

    /// <summary>
    /// Gets or sets the human-readable display name of the service.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of what this service provides.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the service implementation version (e.g. "1.0.0").
    /// </summary>
    public string? Version { get; set; }

    /// <summary>
    /// Gets or sets the service contract version targeted by this service.
    /// Defaults to <see cref="ServiceContractVersion.Current"/>.
    /// </summary>
    public string ContractVersion { get; set; } = ServiceContractVersion.Current;

    /// <summary>
    /// Gets or sets the capability identifiers declared by this service.
    /// </summary>
    public string[]? Capabilities { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpServiceAttribute"/> class.
    /// </summary>
    public AutoSharpServiceAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpServiceAttribute"/> class with a specified service identifier.
    /// </summary>
    /// <param name="serviceId">The unique service identifier.</param>
    public AutoSharpServiceAttribute(string serviceId)
    {
        ServiceId = serviceId;
    }
}

