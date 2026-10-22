namespace AutoPackages.Abstractions;

/// <summary>
/// Declares a capability exposed or required by an AutoSharp service plugin or assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Assembly, Inherited = false, AllowMultiple = true)]
public sealed class AutoSharpCapabilityAttribute : Attribute
{
    /// <summary>
    /// Gets the unique identifier of the capability (e.g. "text-transform", "file-io").
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets or sets the human-readable display name of the capability.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of what this capability entails.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this capability is required.
    /// </summary>
    public bool IsRequired { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpCapabilityAttribute"/> class.
    /// </summary>
    /// <param name="id">The unique capability identifier.</param>
    public AutoSharpCapabilityAttribute(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
    }
}

