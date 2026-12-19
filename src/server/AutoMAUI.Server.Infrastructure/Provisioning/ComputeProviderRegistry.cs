using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Resolves registered <see cref="IComputeProvider"/> adapters by <see cref="ComputeProviderKind"/>.
/// </summary>
/// <param name="providers">All registered compute provider adapters.</param>
internal sealed class ComputeProviderRegistry(
    IEnumerable<IComputeProvider> providers) : IComputeProviderRegistry
{
    /// <summary>
    /// Lookup map keyed by <see cref="ComputeProviderKind"/>.
    /// </summary>
    private readonly Dictionary<ComputeProviderKind, IComputeProvider> _providers =
        providers.ToDictionary(static p => p.ProviderKind);

    /// <summary>
    /// Resolves the compute provider adapter for <paramref name="providerKind"/>, or <see langword="null"/>.
    /// </summary>
    public IComputeProvider? GetProvider(ComputeProviderKind providerKind)
    {
        return _providers.GetValueOrDefault(providerKind);
    }

    /// <summary>
    /// Lists all registered compute provider kinds.
    /// </summary>
    public IReadOnlyList<ComputeProviderKind> GetRegisteredProviders()
    {
        return _providers.Keys.OrderBy(static k => k).ToArray();
    }
}
