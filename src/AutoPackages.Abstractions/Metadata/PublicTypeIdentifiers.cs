namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Stable public type identifiers supported by the AutoSharp service contract and automation graph.
/// Third-party service inputs, outputs, and properties declare these identifiers rather than CLR type names.
/// </summary>
public static class PublicTypeIdentifiers
{
    /// <summary>
    /// Type identifier for UTF-8 textual strings.
    /// </summary>
    public const string String = "string";

    /// <summary>
    /// Type identifier for 32-bit signed integers.
    /// </summary>
    public const string Integer = "int";

    /// <summary>
    /// Type identifier for 64-bit signed integers.
    /// </summary>
    public const string Long = "long";

    /// <summary>
    /// Type identifier for double-precision floating-point numbers.
    /// </summary>
    public const string Double = "double";

    /// <summary>
    /// Type identifier for boolean truth values.
    /// </summary>
    public const string Boolean = "bool";

    /// <summary>
    /// Type identifier for date and time values.
    /// </summary>
    public const string DateTime = "datetime";

    /// <summary>
    /// Type identifier for raw binary byte arrays.
    /// </summary>
    public const string Binary = "bytes";

    /// <summary>
    /// Type identifier for arbitrary structured objects or JSON payloads.
    /// </summary>
    public const string Object = "object";

    /// <summary>
    /// Type identifier representing the absence of a value (void return).
    /// </summary>
    public const string Void = "void";

    /// <summary>
    /// Gets all standard recognized type identifiers in the v1.0 service contract.
    /// </summary>
    public static readonly IReadOnlySet<string> AllKnown = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        String,
        Integer,
        Long,
        Double,
        Boolean,
        DateTime,
        Binary,
        Object,
        Void
    };

    /// <summary>
    /// Determines whether the given type identifier is recognized in this contract version.
    /// </summary>
    /// <param name="identifier">The type identifier string.</param>
    /// <returns><c>true</c> if recognized; otherwise, <c>false</c>.</returns>
    public static bool IsKnown(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && AllKnown.Contains(identifier.Trim());
}

