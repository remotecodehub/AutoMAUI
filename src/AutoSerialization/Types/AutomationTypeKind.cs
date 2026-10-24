namespace AutoSerialization;

/// <summary>
/// Classifies the category of a value type in the AutoMAUI platform-independent type system (Issue #10).
/// </summary>
public enum AutomationTypeKind
{
    /// <summary>
    /// Standard primitive or built-in value type (e.g. string, int, long, double, bool, datetime, bytes, object).
    /// </summary>
    Primitive,

    /// <summary>
    /// Homogeneous collection type containing elements of an inner <see cref="AutomationTypeDescriptor"/> (e.g. string[], int[]).
    /// </summary>
    Collection,

    /// <summary>
    /// Structured or custom domain type defined by a service plugin or schema (e.g. service/Acme.Pdf/InvoiceRecord).
    /// </summary>
    Structured,

    /// <summary>
    /// Absence of a return value (action with no output). Cannot be nullable, a collection element, or assigned to inputs.
    /// </summary>
    Void,

    /// <summary>
    /// Type of a literal <c>null</c> value reference before assignment to a target nullable type.
    /// Distinguishes "valor nulo" (null value) from "tipo do valor" (nullable value type T?).
    /// </summary>
    Null,

    /// <summary>
    /// Unrecognized or unresolved type identifier. Preserved deterministically so diagnostics can be reported without throwing.
    /// </summary>
    Unknown
}

