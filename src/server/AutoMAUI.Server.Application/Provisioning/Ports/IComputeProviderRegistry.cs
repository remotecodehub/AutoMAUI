using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Ports;

/// <summary>
/// Resolves registered <see cref="IComputeProvider"/> adapters by <see cref="ComputeProviderKind"/>.
/// </summary>
public interface IComputeProviderRegistry
{
    /// <summary>
    /// Resolves the compute provider adapter for <paramref name="providerKind"/>, or <see langword="null"/> if not registered.
    /// </summary>
    IComputeProvider? GetProvider(ComputeProviderKind providerKind);

    /// <summary>
    /// Returns all registered compute provider kinds.
    /// </summary>
    IReadOnlyList<ComputeProviderKind> GetRegisteredProviders();
}
