using System.Net;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Default <see cref="IHostAddressResolver"/> delegating to <see cref="Dns.GetHostAddressesAsync(string, CancellationToken)"/>.
/// </summary>
internal sealed class SystemHostAddressResolver : IHostAddressResolver
{
    /// <summary>
    /// Resolves the supplied hostname using the system DNS resolver.
    /// </summary>
    /// <param name="host">The hostname to resolve.</param>
    /// <param name="cancellationToken">A token that cancels the DNS lookup.</param>
    /// <returns>The resolved IP addresses.</returns>
    public Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken = default)
    {
        return Dns.GetHostAddressesAsync(host, cancellationToken);
    }
}
