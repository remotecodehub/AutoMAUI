namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Contains client-side manifest validation outcome and diagnostics.</summary>
public sealed record ManifestValidationReport(bool IsValid, string? SchemaVersion, IReadOnlyList<ManifestValidationDiagnostic> Diagnostics);
