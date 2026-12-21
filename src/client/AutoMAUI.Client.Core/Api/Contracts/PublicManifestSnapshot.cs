namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Describes public manifest retrieval and cache state.</summary>
/// <param name="Manifest">The validated manifest, or null when unavailable.</param>
/// <param name="FetchedAtUtc">The time the manifest was fetched.</param>
/// <param name="IsCached">Whether this result came from the bounded in-memory cache.</param>
/// <param name="IsCompatible">Whether the root schema and versions are supported.</param>
/// <param name="Diagnostic">A safe user-facing diagnostic when retrieval or compatibility failed.</param>
public sealed record PublicManifestSnapshot(PublicManifestDocument? Manifest, DateTimeOffset? FetchedAtUtc, bool IsCached, bool IsCompatible, string? Diagnostic);
