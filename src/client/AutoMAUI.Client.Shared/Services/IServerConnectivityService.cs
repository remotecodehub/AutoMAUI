namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Coordinates on-demand connectivity checks against the AutoMAUI Server health endpoints.
/// </summary>
public interface IServerConnectivityService
{
    /// <summary>
    /// Occurs whenever <see cref="CurrentSnapshot"/> transitions to a new state.
    /// </summary>
    event Action? Changed;

    /// <summary>
    /// Gets the latest connectivity snapshot.
    /// </summary>
    ServerConnectivitySnapshot CurrentSnapshot { get; }

    /// <summary>
    /// Performs an on-demand connectivity check using <c>GET /health/live</c> and <c>GET /health/ready</c>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the connectivity check.</param>
    /// <returns>The updated <see cref="ServerConnectivitySnapshot"/>.</returns>
    Task<ServerConnectivitySnapshot> CheckConnectivityAsync(CancellationToken cancellationToken = default);
}
