using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic, configurable fake <see cref="IInferenceProvider"/> supporting all Stage 05 lifecycle and failure scenarios.
/// </summary>
internal sealed class FakeInferenceProvider : IInferenceProvider
{
    /// <summary>
    /// Lock synchronizing state transitions and concurrency counters.
    /// </summary>
    private readonly Lock _lock = new();

    /// <summary>
    /// Current lifecycle state.
    /// </summary>
    private InferenceProviderState _state = InferenceProviderState.Stopped;

    /// <summary>
    /// Current safe status message.
    /// </summary>
    private string? _message = "Fake inference provider is stopped.";

    /// <summary>
    /// Active concurrent generation counter.
    /// </summary>
    private int _activeGenerations;

    /// <summary>
    /// Gets or sets the logical provider name.
    /// </summary>
    public string ProviderName { get; set; } = "Fake";

    /// <summary>
    /// Gets or sets the simulated model identifier.
    /// </summary>
    public string? ModelId { get; set; } = "fake-gguf-7b";

    /// <summary>
    /// Gets or sets the capability profile reported by this fake.
    /// </summary>
    public InferenceProviderCapabilities Capabilities { get; set; } = new(
        SupportsStructuredJson: true,
        SupportsWarmUp: true,
        SupportsStatusCheck: true);

    /// <summary>
    /// Gets the total number of times <see cref="WarmUpAsync"/> was invoked on the provider.
    /// </summary>
    public int WarmUpCallCount { get; private set; }

    /// <summary>
    /// Gets the maximum number of concurrent <see cref="GenerateStructuredAsync"/> calls observed simultaneously.
    /// </summary>
    public int MaxObservedConcurrency { get; private set; }

    /// <summary>
    /// Gets or sets an optional delegate overriding warm-up behavior.
    /// </summary>
    public Func<CancellationToken, Task<InferenceProviderStatus>>? WarmUpHandler { get; set; }

    /// <summary>
    /// Gets or sets an optional delegate overriding structured generation behavior.
    /// </summary>
    public Func<StructuredGenerationRequest, CancellationToken, Task<StructuredGenerationResult>>? GenerationHandler { get; set; }

    /// <summary>
    /// Sets the current provider state directly for test setup.
    /// </summary>
    /// <param name="state">The desired lifecycle state.</param>
    /// <param name="message">An optional safe status message.</param>
    public void SetState(InferenceProviderState state, string? message = null)
    {
        lock (_lock)
        {
            _state = state;
            _message = message;
        }
    }

    /// <summary>
    /// Returns the current lifecycle status without triggering warm-up or model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status query.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateStatus());
    }

    /// <summary>
    /// Simulates asynchronous warm-up and increments <see cref="WarmUpCallCount"/>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels warm-up.</param>
    /// <returns>The resulting <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            WarmUpCallCount++;
            _state = InferenceProviderState.LoadingModel;
            _message = "Loading fake model.";
        }

        if (WarmUpHandler is not null)
        {
            var custom = await WarmUpHandler(cancellationToken);
            SetState(custom.State, custom.SafeMessage);
            return custom;
        }

        cancellationToken.ThrowIfCancellationRequested();
        SetState(InferenceProviderState.Ready, "Fake inference provider is ready.");
        return CreateStatus();
    }

    /// <summary>
    /// Simulates structured JSON generation while tracking observed concurrency.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>The simulated <see cref="StructuredGenerationResult"/>.</returns>
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _activeGenerations++;
            if (_activeGenerations > MaxObservedConcurrency)
            {
                MaxObservedConcurrency = _activeGenerations;
            }
        }

        try
        {
            if (GenerationHandler is not null)
            {
                return await GenerationHandler(request, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return StructuredGenerationResult.Success("""{"summary":"ok","steps":[]}""", ModelId);
        }
        finally
        {
            lock (_lock)
            {
                _activeGenerations--;
            }
        }
    }

    /// <summary>
    /// Creates a point-in-time status snapshot from the current fake state.
    /// </summary>
    /// <returns>An <see cref="InferenceProviderStatus"/> instance.</returns>
    private InferenceProviderStatus CreateStatus()
    {
        lock (_lock)
        {
            return new InferenceProviderStatus(
                ProviderName,
                _state,
                ModelId,
                Capabilities,
                DateTimeOffset.UtcNow,
                _message);
        }
    }
}
