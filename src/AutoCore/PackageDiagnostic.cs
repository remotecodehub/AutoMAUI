namespace AutoCore;

/// <summary>
/// Represents an actionable validation diagnostic produced when inspecting, validating, or extracting an automation package.
/// </summary>
public sealed record PackageDiagnostic(
    string Code,
    string Message,
    DiagnosticSeverity Severity = DiagnosticSeverity.Error,
    string? Path = null)
{
    public override string ToString()
    {
        var location = string.IsNullOrEmpty(Path) ? string.Empty : $" [{Path}]";
        return $"{Severity} ({Code}){location}: {Message}";
    }
}

