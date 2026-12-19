namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents a single machine-readable validation diagnostic produced while validating a custom action manifest.
/// </summary>
/// <param name="Code">The stable validation error code aligned with the public manifest contract.</param>
/// <param name="Field">The JSON path or logical field associated with the diagnostic.</param>
/// <param name="Message">A safe, actionable diagnostic message.</param>
public sealed record ManifestValidationError(string Code, string Field, string Message);
