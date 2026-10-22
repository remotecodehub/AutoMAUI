namespace AutoPackages.Abstractions;

/// <summary>
/// Severity level of a service contract diagnostic.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>
    /// Informational diagnostic.
    /// </summary>
    Info,

    /// <summary>
    /// Warning diagnostic.
    /// </summary>
    Warning,

    /// <summary>
    /// Error diagnostic indicating contract invalidity.
    /// </summary>
    Error
}

