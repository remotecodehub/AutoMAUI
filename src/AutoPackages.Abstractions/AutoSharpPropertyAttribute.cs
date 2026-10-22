namespace AutoPackages.Abstractions;

/// <summary>
/// Configures metadata for a configurable property exposed by an <see cref="IAutoSharpService"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class AutoSharpPropertyAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the unique identifier of the property within the service.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the human-readable display name of the property.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of the property.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this property is required to be configured.
    /// </summary>
    public bool IsRequired { get; set; }

    /// <summary>
    /// Gets or sets the default value for the property.
    /// </summary>
    public object? DefaultValue { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpPropertyAttribute"/> class.
    /// </summary>
    public AutoSharpPropertyAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpPropertyAttribute"/> class with a specified property identifier.
    /// </summary>
    /// <param name="id">The property identifier.</param>
    public AutoSharpPropertyAttribute(string id)
    {
        Id = id;
    }
}

