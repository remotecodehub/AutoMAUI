namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes a single input parameter declared by a custom action in a registered manifest.
/// </summary>
/// <param name="Name">The parameter name.</param>
/// <param name="Type">The declared parameter data type (string, integer, number, boolean, array, object, uri, duration).</param>
/// <param name="Required">Whether the parameter is required.</param>
/// <param name="Description">Human-readable description of the parameter.</param>
/// <param name="DefaultValueJson">Optional raw JSON representation of the default value.</param>
/// <param name="AllowedValuesJson">Optional raw JSON representations of allowed values.</param>
/// <param name="NumericConstraints">Optional numeric constraints.</param>
/// <param name="StringConstraints">Optional string constraints.</param>
/// <param name="Sensitive">Whether the parameter carries sensitive data that must not be logged.</param>
public sealed record ManifestActionParameter(
    string Name,
    string Type,
    bool Required,
    string Description,
    string? DefaultValueJson,
    IReadOnlyList<string> AllowedValuesJson,
    ManifestNumericConstraints? NumericConstraints,
    ManifestStringConstraints? StringConstraints,
    bool Sensitive);
