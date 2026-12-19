using System.Net;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Resolves hostnames to IP addresses for outbound HTTP destination policy validation and DNS-pinned connections.
/// </summary>
internal interface IHostAddressResolver
{
    /// <summary>
    /// Resolves the supplied hostname into its IP addresses.
    /// </summary>
    /// <param name="host">The hostname to resolve.</param>
    /// <param name="cancellationToken">A token that cancels the DNS lookup.</param>
    /// <returns>The resolved IP addresses.</returns>
    Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken = default);
}
