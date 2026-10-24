namespace AutoSerialization;

/// <summary>
/// Classifies the conversion relationship between a source <see cref="AutomationTypeDescriptor"/>
/// and a target <see cref="AutomationTypeDescriptor"/> in the AutoMAUI type system (Issue #10).
/// </summary>
/// <remarks>
/// Issue #10 defines and classifies conversions declaratively without executing runtime value conversions.
/// </remarks>
public enum TypeConversionKind
{
    /// <summary>
    /// Source and target types are identical (<c>T -&gt; T</c>).
    /// </summary>
    Identity,

    /// <summary>
    /// Implicit conversion is permitted automatically during assignment or edge connection
    /// (e.g. nullable widening <c>T -&gt; T?</c>, <c>null -&gt; T?</c>, numeric widening <c>int -&gt; long</c>,
    /// <c>int -&gt; double</c>, <c>long -&gt; double</c>, or reference/value upcast to <c>object</c> / <c>object?</c>).
    /// </summary>
    Implicit,

    /// <summary>
    /// Conversion is not implicit, but is recognized as a valid explicit conversion operation for future
    /// conversion nodes or expressions (e.g. <c>string -&gt; int</c>, <c>string -&gt; bool</c>, <c>object -&gt; string</c>,
    /// numeric narrowing <c>double -&gt; int</c>, or nullable narrowing <c>T? -&gt; T</c>).
    /// </summary>
    Explicit,

    /// <summary>
    /// Conversion is not supported by the automation type system (e.g. <c>int -&gt; bool</c>, <c>null -&gt; string</c>,
    /// <c>string[] -&gt; int[]</c>, or <c>void</c> conversions).
    /// </summary>
    Unsupported
}

/// <summary>
/// Detailed, deterministic result of evaluating type assignability or conversion classification
/// between a source type and a target type (Issue #10).
/// </summary>
public sealed record TypeCompatibilityResult
{
    /// <summary>
    /// Indicates whether a value of <see cref="SourceType"/> can be assigned directly (implicitly) to <see cref="TargetType"/>.
    /// True when <see cref="ConversionKind"/> is <see cref="TypeConversionKind.Identity"/> or <see cref="TypeConversionKind.Implicit"/>.
    /// </summary>
    public required bool IsAssignable { get; init; }

    /// <summary>
    /// Classification of the conversion between <see cref="SourceType"/> and <see cref="TargetType"/>.
    /// </summary>
    public required TypeConversionKind ConversionKind { get; init; }

    /// <summary>
    /// The evaluated source type descriptor.
    /// </summary>
    public required AutomationTypeDescriptor SourceType { get; init; }

    /// <summary>
    /// The evaluated target type descriptor.
    /// </summary>
    public required AutomationTypeDescriptor TargetType { get; init; }

    /// <summary>
    /// Primary diagnostic code when <see cref="IsAssignable"/> is <c>false</c>; <c>null</c> when assignable.
    /// </summary>
    public string? DiagnosticCode { get; init; }

    /// <summary>
    /// Human-readable explanation of the compatibility or incompatibility reason.
    /// </summary>
    public required string Message { get; init; }
}

