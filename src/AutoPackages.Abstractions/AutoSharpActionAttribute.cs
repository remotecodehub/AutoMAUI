namespace AutoPackages.Abstractions;

/// <summary>
/// Marks a public method on an <see cref="IAutoSharpService"/> as an invocable action node in the automation graph.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class AutoSharpActionAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the unique action identifier within the service (e.g. "format-text").
    /// </summary>
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the human-readable display name of the action.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of what this action does.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the required capability identifiers needed to execute this action.
    /// </summary>
    public string[]? RequiredCapabilities { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpActionAttribute"/> class.
    /// </summary>
    public AutoSharpActionAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoSharpActionAttribute"/> class with a specified action identifier.
    /// </summary>
    /// <param name="id">The action identifier.</param>
    public AutoSharpActionAttribute(string id)
    {
        Id = id;
    }
}

