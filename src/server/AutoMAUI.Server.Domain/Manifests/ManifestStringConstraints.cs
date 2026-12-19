namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents structured string validation constraints declared on a custom action parameter.
/// </summary>
/// <param name="MinLength">Optional inclusive minimum string length.</param>
/// <param name="MaxLength">Optional inclusive maximum string length.</param>
/// <param name="Format">Optional structured format constraint (e.g. uri, email, uuid, date-time, hostname).</param>
/// <param name="Prefix">Optional required prefix.</param>
/// <param name="Suffix">Optional required suffix.</param>
/// <param name="Regex">Optional ReDoS-validated regular expression pattern.</param>
public sealed record ManifestStringConstraints(
    int? MinLength,
    int? MaxLength,
    string? Format,
    string? Prefix,
    string? Suffix,
    string? Regex);
