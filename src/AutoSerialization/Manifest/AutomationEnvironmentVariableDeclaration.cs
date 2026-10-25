namespace AutoSerialization;

/// <summary>
/// Declares an environment variable requirement in the automation manifest (Issue #2 &amp; Issue #4).
/// Distinct from secrets (Issue #5); never persists resolved runtime environment values in the package.
/// </summary>
public sealed record AutomationEnvironmentVariableDeclaration
{
    /// <summary>
    /// Environment variable name (e.g., "AUTOMATION_ENV", "API_BASE_URL").
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Optional canonical automation type descriptor string for validating and converting the environment value
    /// (e.g., "string", "int", "bool", "double", "datetime"). Defaults to "string" when omitted.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// Optional human-readable description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the environment variable must be present at runtime when no <see cref="DefaultValue"/> is provided.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Optional fallback default string value if the environment variable is not set in the host environment.
    /// </summary>
    public string? DefaultValue { get; init; }

    /// <summary>
    /// Resolves the canonical <see cref="AutomationTypeDescriptor"/> for this environment variable declaration.
    /// Defaults to <see cref="AutomationTypeDescriptor.String"/> when <see cref="Type"/> is omitted.
    /// </summary>
    public bool TryResolveTypeDescriptor(out AutomationTypeDescriptor descriptor)
    {
        if (string.IsNullOrWhiteSpace(Type))
        {
            descriptor = Required
                ? AutomationTypeDescriptor.String
                : AutomationTypeDescriptor.NullableString;
            return true;
        }

        return VariableTypeHelper.TryResolveVariableType(Type, out descriptor);
    }
}
