namespace AutoCore;

/// <summary>
/// Represents the result of an automation package validation operation, containing structured diagnostics.
/// </summary>
public sealed class PackageValidationResult
{
    private readonly List<PackageDiagnostic> _diagnostics;

    public PackageValidationResult(IEnumerable<PackageDiagnostic>? diagnostics = null)
    {
        _diagnostics = diagnostics?.ToList() ?? new List<PackageDiagnostic>();
    }

    /// <summary>
    /// Indicates whether the validation succeeded (no error diagnostics present).
    /// </summary>
    public bool IsValid => _diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    /// <summary>
    /// All diagnostics produced during validation.
    /// </summary>
    public IReadOnlyList<PackageDiagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// All error diagnostics produced during validation.
    /// </summary>
    public IEnumerable<PackageDiagnostic> Errors => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// All warning diagnostics produced during validation.
    /// </summary>
    public IEnumerable<PackageDiagnostic> Warnings => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning);

    /// <summary>
    /// All info diagnostics produced during validation.
    /// </summary>
    public IEnumerable<PackageDiagnostic> Infos => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Info);

    public static PackageValidationResult Success() => new();

    public static PackageValidationResult Failure(IEnumerable<PackageDiagnostic> diagnostics) => new(diagnostics);

    public static PackageValidationResult Failure(string code, string message, string? path = null) =>
        new(new[] { new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path) });

    public void AddDiagnostic(PackageDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _diagnostics.Add(diagnostic);
    }

    public void AddError(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path));

    public void AddWarning(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Warning, path));

    public void AddInfo(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Info, path));
}

