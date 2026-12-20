using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using Microsoft.Extensions.DependencyInjection;

namespace AutoMAUI.Server.Infrastructure.Inference.SelfHosted;

/// <summary>
/// Dynamic <see cref="IInferenceProvider"/> router that enables live switching between a connected
/// <see cref="SelfHostedInferenceProvider"/> and the configured baseline provider without restarting the server.
/// Never performs automatic fallback when a connected self-hosted provider fails.
/// </summary>
internal sealed class DynamicInferenceProviderRouter(
    IInferenceProvider baselineProvider,
    SelfHostedInferenceProvider selfHostedProvider,
    IServiceScopeFactory scopeFactory) : IInferenceProvider
{
    /// <summary>Lock guarding dynamic active provider selection state.</summary>
    private readonly Lock _switchLock = new();

    /// <summary>Currently active self-hosted profile ID, or <see langword="null"/> when baseline provider is active.</summary>
    private Guid? _activeSelfHostedProfileId;

    /// <summary>Indicates whether initial active state has been hydrated from SQLite.</summary>
    private bool _hydratedFromStore;

    /// <summary>Gets the logical name of the currently selected provider.</summary>
    public string ProviderName => ResolveCurrentProviderSync().ProviderName;

    /// <summary>Gets the capability profile of the currently selected provider.</summary>
    public InferenceProviderCapabilities Capabilities => ResolveCurrentProviderSync().Capabilities;

    /// <summary>Dynamically activates a validated self-hosted profile without requiring server restart.</summary>
    public void ActivateSelfHosted(Guid profileId)
    {
        lock (_switchLock)
        {
            _activeSelfHostedProfileId = profileId;
            _hydratedFromStore = true;
        }

        selfHostedProvider.ResetCachedState("Self-hosted inference profile activated.");
    }

    /// <summary>Dynamically deactivates self-hosted routing and returns to the configured baseline provider.</summary>
    public void DeactivateSelfHosted(Guid? expectedProfileId = null)
    {
        lock (_switchLock)
        {
            if (expectedProfileId is null || _activeSelfHostedProfileId == expectedProfileId)
            {
                _activeSelfHostedProfileId = null;
            }

            _hydratedFromStore = true;
        }

        selfHostedProvider.ResetCachedState("Self-hosted inference profile disconnected.");
    }

    /// <inheritdoc />
    public async Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var provider = await ResolveCurrentProviderAsync(cancellationToken);
        return await provider.GetStatusAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        var provider = await ResolveCurrentProviderAsync(cancellationToken);
        return await provider.WarmUpAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = await ResolveCurrentProviderAsync(cancellationToken);
        return await provider.GenerateStructuredAsync(request, cancellationToken);
    }

    /// <summary>Synchronously selects the active provider using the cached routing state.</summary>
    private IInferenceProvider ResolveCurrentProviderSync()
    {
        lock (_switchLock)
        {
            return _activeSelfHostedProfileId.HasValue ? selfHostedProvider : baselineProvider;
        }
    }

    /// <summary>Hydrates persisted active self-hosted state once if needed and returns the active provider.</summary>
    private async Task<IInferenceProvider> ResolveCurrentProviderAsync(CancellationToken cancellationToken)
    {
        bool needsHydration;
        Guid? activeId;
        lock (_switchLock)
        {
            needsHydration = !_hydratedFromStore;
            activeId = _activeSelfHostedProfileId;
        }

        if (needsHydration)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var repo = scope.ServiceProvider.GetService<ISelfHostedProfileRepository>();
                if (repo is not null)
                {
                    var activeProfile = await repo.GetActiveAsync(cancellationToken);
                    lock (_switchLock)
                    {
                        if (!_hydratedFromStore)
                        {
                            _activeSelfHostedProfileId = activeProfile?.Id;
                            _hydratedFromStore = true;
                        }

                        activeId = _activeSelfHostedProfileId;
                    }
                }
            }
            catch
            {
                // Ignore hydration failure when database is not yet migrated during early startup; fall back to baseline.
            }
        }

        return activeId.HasValue ? selfHostedProvider : baselineProvider;
    }
}
