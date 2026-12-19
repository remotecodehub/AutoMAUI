using AutoMAUI.Server.Application.Manifests.Contracts;

namespace AutoMAUI.Server.Application.Manifests.Ports;

/// <summary>
/// Application port for validating untrusted custom action manifest JSON documents against the public manifest contract.
/// </summary>
public interface ICustomManifestValidator
{
    /// <summary>
    /// Validates a raw UTF-8 custom action manifest JSON string against JSON Schema Draft 2020-12 and semantic rules.
    /// </summary>
    /// <param name="rawManifestJson">The untrusted raw JSON payload.</param>
    /// <param name="cancellationToken">A token that cancels the validation operation.</param>
    /// <returns>A <see cref="ParsedManifestValidationResult"/> containing structured diagnostics and parsed metadata when valid.</returns>
    Task<ParsedManifestValidationResult> ValidateAsync(
        string rawManifestJson,
        CancellationToken cancellationToken = default);
}
