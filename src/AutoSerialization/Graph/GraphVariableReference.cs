namespace AutoSerialization;

/// <summary>
/// References an automation variable by stable identity.
/// Preserves the identity and optional type hint so that the variable system (Issue #4) and
/// runtime (Issue #13) can resolve the variable value without requiring full scope evaluation during
/// graph validation.
/// </summary>
/// <remarks>
/// This model does not implement: variable scopes, runtime lifetime, environment resolution,
/// secret resolution, value propagation, or expression evaluation. Those belong to Issues #4, #5, #11, #12.
/// </remarks>
public sealed record GraphVariableReference
{
    /// <summary>
    /// Stable variable name as declared in the automation manifest or script variables section.
    /// </summary>
    public string VariableName { get; init; } = string.Empty;

    /// <summary>
    /// Optional declared type hint for the variable, preserved as a raw string token.
    /// The type system (Issue #10) is responsible for interpreting and validating this token.
    /// </summary>
    public string? TypeHint { get; init; }

    /// <summary>Initializes an empty variable reference.</summary>
    public GraphVariableReference() { }

    /// <summary>Initializes a variable reference with the given variable name.</summary>
    public GraphVariableReference(string variableName, string? typeHint = null)
    {
        VariableName = variableName;
        TypeHint = typeHint;
    }
}

