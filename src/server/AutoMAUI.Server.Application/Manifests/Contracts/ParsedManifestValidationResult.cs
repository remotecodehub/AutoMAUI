using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Combines the structured <see cref="ManifestValidationResult"/> with the parsed manifest document and schema provenance metadata.
/// </summary>
/// <param name="Validation">The validation outcome and diagnostics.</param>
/// <param name="Document">The parsed manifest document when valid; otherwise <see langword="null"/>.</param>
/// <param name="SchemaSource">The provenance source of the validation schema (e.g. EmbeddedFallback, RemoteCached, Fake, Unavailable).</param>
public sealed record ParsedManifestValidationResult(
    ManifestValidationResult Validation,
    ParsedManifestDocument? Document,
    string SchemaSource);
