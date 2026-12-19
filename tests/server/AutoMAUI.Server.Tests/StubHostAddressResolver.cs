using System.Net;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic <see cref="IHostAddressResolver"/> test double returning configured IP addresses per host.
/// </summary>
/// <param name="entries">Mapping of hostnames to resolved IP addresses.</param>
internal sealed class StubHostAddressResolver(IReadOnlyDictionary<string, IPAddress[]> entries) : IHostAddressResolver
{
    /// <summary>
    /// Returns the configured IP addresses for the supplied hostname.
    /// </summary>
    /// <param name="host">The hostname to resolve.</param>
    /// <param name="cancellationToken">A token that cancels the lookup.</param>
    /// <returns>The configured IP addresses, or an empty array when unknown.</returns>
    public Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(entries.TryGetValue(host, out var addresses) ? addresses : []);
    }
}
