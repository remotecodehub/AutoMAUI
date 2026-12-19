using AutoMAUI.Server.Application.Manifests.Contracts;

namespace AutoMAUI.Server.Application.Manifests.Ports;

/// <summary>
/// Application port supplying validated, version-aware snapshots of the public AutoMAUI <c>manifestValidation</c> contract.
/// </summary>
public interface IManifestSchemaProvider
{
    /// <summary>
    /// Retrieves a validated <see cref="ManifestValidationContractSnapshot"/> supporting the optional requested schema version.
    /// </summary>
    /// <param name="requestedSchemaVersion">Optional custom manifest schema version requested by the caller.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The validated contract snapshot, or <see langword="null"/> if no schema provider source is available.</returns>
    Task<ManifestValidationContractSnapshot?> GetContractAsync(
        string? requestedSchemaVersion = null,
        CancellationToken cancellationToken = default);
}
