namespace AutoPackages.Abstractions;

/// <summary>
/// Configures metadata for an action output port or return value in an <see cref="IAutoSharpService"/>.
/// </summary>
[AttributeUsage(AttributeTargets.ReturnValue | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class AutoSharpOutputAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the unique identifier of the output port within the action.
    /// Defaults to "result".
    /// </summary>
    public string Id { get; set; } = "result";

    /// <summary>
    /// Gets or sets the human-readable display name of the output port.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of the output value.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpOutputAttribute"/> class.
    /// </summary>
    public AutoSharpOutputAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpOutputAttribute"/> class with a specified output identifier.
    /// </summary>
    /// <param name="id">The output identifier.</param>
    public AutoSharpOutputAttribute(string id)
    {
        Id = id;
    }
}

