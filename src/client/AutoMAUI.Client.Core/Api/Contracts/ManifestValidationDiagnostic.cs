namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>A machine-readable client-side manifest validation diagnostic.</summary>
public sealed record ManifestValidationDiagnostic(string Code, string Field, string Message);
