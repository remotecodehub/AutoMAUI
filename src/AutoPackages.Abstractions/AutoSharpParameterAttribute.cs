namespace AutoPackages.Abstractions;

/// <summary>
/// Configures metadata for a parameter of an action method in an <see cref="IAutoSharpService"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter, Inherited = false, AllowMultiple = false)]
public sealed class AutoSharpParameterAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the stable name of the input port or parameter.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the human-readable display name of the parameter.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of the parameter.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this parameter is required.
    /// </summary>
    public bool IsRequired { get; set; } = true;

    /// <summary>
    /// Gets or sets the default value for the parameter when not provided.
    /// </summary>
    public object? DefaultValue { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpParameterAttribute"/> class.
    /// </summary>
    public AutoSharpParameterAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpParameterAttribute"/> class with a specified parameter name.
    /// </summary>
    /// <param name="name">The parameter name.</param>
    public AutoSharpParameterAttribute(string name)
    {
        Name = name;
    }
}

