namespace AutoPackages.Abstractions;

/// <summary>
/// Represents a structured, actionable diagnostic produced when validating a service contract descriptor.
/// </summary>
/// <param name="Code">The stable diagnostic code from <see cref="ServiceContractDiagnosticCodes"/>.</param>
/// <param name="Message">A descriptive message explaining the diagnostic.</param>
/// <param name="Severity">The severity level (Error, Warning, Info).</param>
/// <param name="Target">The affected target identifier or member name (optional).</param>
public sealed record ServiceContractDiagnostic(
    string Code,
    string Message,
    DiagnosticSeverity Severity = DiagnosticSeverity.Error,
    string? Target = null)
{
    /// <inheritdoc />
    public override string ToString()
    {
        var targetStr = string.IsNullOrEmpty(Target) ? string.Empty : $" [{Target}]";
        return $"{Severity} ({Code}){targetStr}: {Message}";
    }
}

