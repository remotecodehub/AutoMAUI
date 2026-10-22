namespace AutoPackages.Abstractions;

/// <summary>
/// Represents the result of validating a service contract descriptor.
/// </summary>
public sealed class ServiceContractValidationResult
{
    private readonly List<ServiceContractDiagnostic> _diagnostics;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceContractValidationResult"/> class.
    /// </summary>
    /// <param name="diagnostics">Optional initial diagnostics.</param>
    public ServiceContractValidationResult(IEnumerable<ServiceContractDiagnostic>? diagnostics = null)
    {
        _diagnostics = diagnostics?.ToList() ?? new List<ServiceContractDiagnostic>();
    }

    /// <summary>
    /// Gets a value indicating whether validation succeeded (no error diagnostics present).
    /// </summary>
    public bool IsValid => _diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    /// <summary>
    /// Gets all diagnostics produced during validation.
    /// </summary>
    public IReadOnlyList<ServiceContractDiagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// Gets all error diagnostics produced during validation.
    /// </summary>
    public IEnumerable<ServiceContractDiagnostic> Errors => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// Gets all warning diagnostics produced during validation.
    /// </summary>
    public IEnumerable<ServiceContractDiagnostic> Warnings => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning);

    /// <summary>
    /// Gets all info diagnostics produced during validation.
    /// </summary>
    public IEnumerable<ServiceContractDiagnostic> Infos => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Info);

    /// <summary>
    /// Creates a successful validation result.
    /// </summary>
    public static ServiceContractValidationResult Success() => new();

    /// <summary>
    /// Creates a failed validation result with the specified diagnostics.
    /// </summary>
    public static ServiceContractValidationResult Failure(IEnumerable<ServiceContractDiagnostic> diagnostics) => new(diagnostics);

    /// <summary>
    /// Creates a failed validation result with a single error diagnostic.
    /// </summary>
    public static ServiceContractValidationResult Failure(string code, string message, string? target = null) =>
        new(new[] { new ServiceContractDiagnostic(code, message, DiagnosticSeverity.Error, target) });

    /// <summary>
    /// Adds a diagnostic to the result.
    /// </summary>
    public void AddDiagnostic(ServiceContractDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _diagnostics.Add(diagnostic);
    }

    /// <summary>
    /// Adds an error diagnostic to the result.
    /// </summary>
    public void AddError(string code, string message, string? target = null) =>
        _diagnostics.Add(new ServiceContractDiagnostic(code, message, DiagnosticSeverity.Error, target));

    /// <summary>
    /// Adds a warning diagnostic to the result.
    /// </summary>
    public void AddWarning(string code, string message, string? target = null) =>
        _diagnostics.Add(new ServiceContractDiagnostic(code, message, DiagnosticSeverity.Warning, target));

    /// <summary>
    /// Adds an informational diagnostic to the result.
    /// </summary>
    public void AddInfo(string code, string message, string? target = null) =>
        _diagnostics.Add(new ServiceContractDiagnostic(code, message, DiagnosticSeverity.Info, target));
}

