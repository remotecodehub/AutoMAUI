using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Retrieves and validates the read-only canonical public manifest.</summary>
public interface IPublicManifestService
{
    /// <summary>Gets cached metadata when fresh, otherwise retrieving the canonical manifest.</summary>
    Task<PublicManifestSnapshot> GetAsync(CancellationToken cancellationToken = default);
    /// <summary>Explicitly bypasses the cache and retrieves the canonical manifest.</summary>
    Task<PublicManifestSnapshot> RefreshAsync(CancellationToken cancellationToken = default);
}
