using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Diagnostic codes specific to variable declarations, scopes, environment bindings,
/// initialization, assignment, and value propagation (Issue #4).
/// </summary>
public static class VariableDiagnosticCodes
{
    /// <summary>Variable or environment variable identifier is missing or violates identifier syntax rules.</summary>
    public const string InvalidVariableIdentifier = DiagnosticCodes.InvalidVariableIdentifier;

    /// <summary>Duplicate variable declaration within the same scope.</summary>
    public const string DuplicateVariableInScope = DiagnosticCodes.DuplicateVariableInScope;

    /// <summary>Variable scope or lifetime is unknown, unsupported, or invalid for the declaration context.</summary>
    public const string InvalidVariableScope = DiagnosticCodes.InvalidVariableScope;

    /// <summary>Variable declares an unknown, void, standalone null, or unsupported automation type.</summary>
    public const string UnsupportedVariableType = DiagnosticCodes.UnsupportedVariableType;

    /// <summary>Required variable or read-only variable is missing an initial, default, environment, or expression value.</summary>
    public const string MissingRequiredVariableValue = DiagnosticCodes.MissingRequiredVariableValue;

    /// <summary>Initial or default value is incompatible with the variable's declared automation type or nullability.</summary>
    public const string IncompatibleInitialValue = DiagnosticCodes.IncompatibleInitialValue;

    /// <summary>Environment variable reference on a variable declaration is malformed or references an undeclared environment variable.</summary>
    public const string InvalidEnvironmentVariableReference = DiagnosticCodes.InvalidEnvironmentVariableReference;

    /// <summary>Required environment variable does not exist in the environment and has no fallback default value.</summary>
    public const string MissingRequiredEnvironmentVariable = DiagnosticCodes.MissingRequiredEnvironmentVariable;

    /// <summary>External environment variable string value cannot be converted to or validated against the declared automation type.</summary>
    public const string EnvironmentValueConversionFailed = DiagnosticCodes.EnvironmentValueConversionFailed;

    /// <summary>Reference to a variable that is not declared in any visible scope.</summary>
    public const string UnresolvedVariableReference = DiagnosticCodes.UnresolvedVariableReference;

    /// <summary>Reference to a variable whose lifetime has ended or whose scope is inaccessible from the current location.</summary>
    public const string InaccessibleVariableScope = DiagnosticCodes.InaccessibleVariableScope;

    /// <summary>Attempt to assign or propagate a value to a read-only variable or environment configuration binding.</summary>
    public const string ReadOnlyVariableAssignment = DiagnosticCodes.ReadOnlyVariableAssignment;

    /// <summary>Assigned or propagated value or source type is incompatible with the target variable's declared type or nullability.</summary>
    public const string IncompatibleVariableAssignment = DiagnosticCodes.IncompatibleVariableAssignment;

    /// <summary>Variable initial expression is syntactically invalid, references unknown symbols, or evaluates to an incompatible type.</summary>
    public const string InvalidInitialExpression = DiagnosticCodes.InvalidInitialExpression;

    /// <summary>Circular dependency detected among variable initialization expressions.</summary>
    public const string CircularVariableInitialization = DiagnosticCodes.CircularVariableInitialization;

    /// <summary>Conflicting variable declaration or conflicting initialization sources across scopes or documents.</summary>
    public const string ConflictingVariableDeclaration = DiagnosticCodes.ConflictingVariableDeclaration;
}

