using AutoCore;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages;

/// <summary>
/// Represents the result of validating a NuGet package against the AutoSharp service package contract.
/// </summary>
public sealed class ServicePackageValidationResult
{
    private readonly List<PackageDiagnostic> _diagnostics;
    private readonly List<ServiceDescriptor> _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServicePackageValidationResult"/> class.
    /// </summary>
    /// <param name="classification">Classification of the package.</param>
    /// <param name="diagnostics">Diagnostics produced during validation.</param>
    /// <param name="packageMetadata">Metadata parsed from .nuspec.</param>
    /// <param name="services">Extracted service descriptors.</param>
    public ServicePackageValidationResult(
        ServicePackageClassification classification = ServicePackageClassification.Valid,
        IEnumerable<PackageDiagnostic>? diagnostics = null,
        ServicePackageMetadata? packageMetadata = null,
        IEnumerable<ServiceDescriptor>? services = null)
    {
        Classification = classification;
        _diagnostics = diagnostics?.ToList() ?? new List<PackageDiagnostic>();
        PackageMetadata = packageMetadata;
        _services = services?.ToList() ?? new List<ServiceDescriptor>();
    }

    /// <summary>
    /// Indicates whether the package is a valid, fully compliant service package with no error diagnostics.
    /// </summary>
    public bool IsValid =>
        Classification == ServicePackageClassification.Valid &&
        _diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    /// <summary>
    /// The classification result of the package evaluation.
    /// </summary>
    public ServicePackageClassification Classification { get; set; }

    /// <summary>
    /// Metadata extracted from the package manifest (.nuspec) and layout.
    /// </summary>
    public ServicePackageMetadata? PackageMetadata { get; set; }

    /// <summary>
    /// The public service descriptors extracted from the package's assemblies.
    /// </summary>
    public IReadOnlyList<ServiceDescriptor> Services => _services;

    /// <summary>
    /// All diagnostics produced during package inspection and validation.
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
    /// All informational diagnostics produced during validation.
    /// </summary>
    public IEnumerable<PackageDiagnostic> Infos => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Info);

    /// <summary>Creates a successful validation result.</summary>
    public static ServicePackageValidationResult ValidPackage(
        ServicePackageMetadata metadata,
        IEnumerable<ServiceDescriptor> services,
        IEnumerable<PackageDiagnostic>? diagnostics = null) =>
        new(ServicePackageClassification.Valid, diagnostics, metadata, services);

    /// <summary>Creates a result indicating the package is an ordinary NuGet package, not a service.</summary>
    public static ServicePackageValidationResult NotAService(
        string message,
        ServicePackageMetadata? metadata = null,
        string? path = null) =>
        new(
            ServicePackageClassification.NotAServicePackage,
            new[] { new PackageDiagnostic(ServicePackageDiagnosticCodes.NotAServicePackage, message, DiagnosticSeverity.Info, path) },
            metadata);

    /// <summary>Creates an invalid package result.</summary>
    public static ServicePackageValidationResult InvalidPackage(
        string code,
        string message,
        string? path = null,
        ServicePackageMetadata? metadata = null) =>
        new(
            ServicePackageClassification.Invalid,
            new[] { new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path) },
            metadata);

    /// <summary>Creates an incompatible package result.</summary>
    public static ServicePackageValidationResult IncompatiblePackage(
        string code,
        string message,
        string? path = null,
        ServicePackageMetadata? metadata = null) =>
        new(
            ServicePackageClassification.Incompatible,
            new[] { new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path) },
            metadata);

    /// <summary>Creates a corrupted package result.</summary>
    public static ServicePackageValidationResult Corrupt(
        string code,
        string message,
        string? path = null) =>
        new(
            ServicePackageClassification.Corrupted,
            new[] { new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path) });

    /// <summary>Adds a diagnostic to the result.</summary>
    public void AddDiagnostic(PackageDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        _diagnostics.Add(diagnostic);
    }

    /// <summary>Adds an error diagnostic to the result.</summary>
    public void AddError(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path));

    /// <summary>Adds a warning diagnostic to the result.</summary>
    public void AddWarning(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Warning, path));

    /// <summary>Adds an informational diagnostic to the result.</summary>
    public void AddInfo(string code, string message, string? path = null) =>
        _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Info, path));

    /// <summary>Adds an extracted service descriptor to the result.</summary>
    public void AddService(ServiceDescriptor service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _services.Add(service);
    }
}
