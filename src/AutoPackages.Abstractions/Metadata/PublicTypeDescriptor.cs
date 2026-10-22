namespace AutoPackages.Abstractions.Metadata;

/// <summary>
/// Platform-independent type descriptor describing the type of an input, output, or property
/// in the public AutoSharp service contract.
/// </summary>
public sealed record PublicTypeDescriptor
{
    /// <summary>
    /// Gets the stable type identifier (e.g. "string", "int", "bool").
    /// </summary>
    public string TypeIdentifier { get; init; }

    /// <summary>
    /// Gets a value indicating whether values of this type may be null.
    /// </summary>
    public bool IsNullable { get; init; }

    /// <summary>
    /// Gets the element type identifier for collection types (optional).
    /// </summary>
    public string? ElementTypeIdentifier { get; init; }

    /// <summary>
    /// Initializes a new instance of the <see cref="PublicTypeDescriptor"/> record.
    /// </summary>
    /// <param name="typeIdentifier">The stable type identifier.</param>
    /// <param name="isNullable">Whether the type is nullable.</param>
    /// <param name="elementTypeIdentifier">Optional element type identifier.</param>
    public PublicTypeDescriptor(string typeIdentifier, bool isNullable = false, string? elementTypeIdentifier = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeIdentifier);
        TypeIdentifier = typeIdentifier;
        IsNullable = isNullable;
        ElementTypeIdentifier = elementTypeIdentifier;
    }

    /// <summary>
    /// Creates a string type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the string can be null.</param>
    public static PublicTypeDescriptor String(bool isNullable = false) => new(PublicTypeIdentifiers.String, isNullable);

    /// <summary>
    /// Creates an integer type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the integer can be null.</param>
    public static PublicTypeDescriptor Integer(bool isNullable = false) => new(PublicTypeIdentifiers.Integer, isNullable);

    /// <summary>
    /// Creates a long integer type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the long integer can be null.</param>
    public static PublicTypeDescriptor Long(bool isNullable = false) => new(PublicTypeIdentifiers.Long, isNullable);

    /// <summary>
    /// Creates a double-precision floating point type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the double can be null.</param>
    public static PublicTypeDescriptor Double(bool isNullable = false) => new(PublicTypeIdentifiers.Double, isNullable);

    /// <summary>
    /// Creates a boolean type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the boolean can be null.</param>
    public static PublicTypeDescriptor Boolean(bool isNullable = false) => new(PublicTypeIdentifiers.Boolean, isNullable);

    /// <summary>
    /// Creates a datetime type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the datetime can be null.</param>
    public static PublicTypeDescriptor DateTime(bool isNullable = false) => new(PublicTypeIdentifiers.DateTime, isNullable);

    /// <summary>
    /// Creates a binary byte array type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the byte array can be null.</param>
    public static PublicTypeDescriptor Binary(bool isNullable = false) => new(PublicTypeIdentifiers.Binary, isNullable);

    /// <summary>
    /// Creates an object type descriptor.
    /// </summary>
    /// <param name="isNullable">Whether the object can be null.</param>
    public static PublicTypeDescriptor Object(bool isNullable = false) => new(PublicTypeIdentifiers.Object, isNullable);

    /// <summary>
    /// Creates a void type descriptor representing no return value.
    /// </summary>
    public static PublicTypeDescriptor Void() => new(PublicTypeIdentifiers.Void, false);

    /// <summary>
    /// Maps a CLR type to its corresponding <see cref="PublicTypeDescriptor"/>.
    /// </summary>
    /// <param name="type">The CLR type.</param>
    /// <returns>A mapped public type descriptor.</returns>
    public static PublicTypeDescriptor FromClrType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (type == typeof(void))
        {
            return Void();
        }

        var underlying = Nullable.GetUnderlyingType(type);
        bool isNullable = underlying != null || !type.IsValueType;
        var actualType = underlying ?? type;

        if (actualType == typeof(string)) return String(isNullable);
        if (actualType == typeof(int) || actualType == typeof(short) || actualType == typeof(byte)) return Integer(isNullable);
        if (actualType == typeof(long)) return Long(isNullable);
        if (actualType == typeof(double) || actualType == typeof(float) || actualType == typeof(decimal)) return Double(isNullable);
        if (actualType == typeof(bool)) return Boolean(isNullable);
        if (actualType == typeof(System.DateTime) || actualType == typeof(DateTimeOffset)) return DateTime(isNullable);
        if (actualType == typeof(byte[])) return Binary(isNullable);

        return Object(isNullable);
    }
}

