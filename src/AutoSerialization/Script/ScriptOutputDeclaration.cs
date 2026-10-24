namespace AutoSerialization;

/// <summary>
/// Declares an output port produced by an automation script node.
/// </summary>
public sealed record ScriptOutputDeclaration
{
    /// <summary>
    /// Name of the output port (e.g. "result", "extractedText", "statusCode").
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Type descriptor or primitive name (e.g. "string", "int", "boolean", "object").
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// Optional variable name to which this output value should be assigned upon completion.
    /// </summary>
    public string? AssignToVariable { get; init; }

    /// <summary>
    /// Optional human-readable description of this output.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Initializes an empty output declaration.
    /// </summary>
    public ScriptOutputDeclaration() { }

    /// <summary>
    /// Initializes an output declaration with a name.
    /// </summary>
    public ScriptOutputDeclaration(string name, string? type = null, string? assignToVariable = null, string? description = null)
    {
        Name = name;
        Type = type;
        AssignToVariable = assignToVariable;
        Description = description;
    }
}

