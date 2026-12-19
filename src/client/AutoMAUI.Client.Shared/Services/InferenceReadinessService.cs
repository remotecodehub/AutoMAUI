using AutoMAUI.Client.Shared.Api.Clients;
using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Coordinates non-blocking startup inference warm-up, bounded in-progress status refreshes,
/// and user-initiated retries without keep-alive or periodic heartbeat polling.
/// </summary>
/// <param name="apiClientFactory">Factory resolving a typed <see cref="IInferenceApiClient"/> per operation.</param>
/// <param name="options">The configured server API options.</param>
/// <param name="statusRefreshInterval">Optional interval between bounded status refreshes while warm-up is in progress.</param>
/// <param name="maxStatusRefreshAttempts">Maximum number of bounded status refresh checks after an in-progress warm-up response.</param>
public sealed class InferenceReadinessService(
    Func<IInferenceApiClient> apiClientFactory,
    ServerApiOptions options,
    TimeSpan? statusRefreshInterval = null,
    int maxStatusRefreshAttempts = InferenceReadinessService.DefaultMaxStatusRefreshAttempts)
    : IInferenceReadinessService, IDisposable
{
    /// <summary>
    /// Default maximum number of bounded status refresh checks while a warm-up is actively in progress.
    /// </summary>
    public const int DefaultMaxStatusRefreshAttempts = 5;

    /// <summary>
    /// Default delay between bounded status refresh checks while a warm-up is actively in progress.
    /// </summary>
    public static readonly TimeSpan DefaultStatusRefreshInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Safe guidance shown when an inference provider is unavailable.
    /// </summary>
    public const string UnavailableReconnectGuidance =
        "The inference provider is currently unavailable. If you are using a temporary remote runtime (such as a personal Google Colab session), the app cannot awaken a terminated runtime automatically—reconnect it through its supported interactive flow and retry.";

    /// <summary>
    /// Serializes warm-up dispatches to prevent concurrent duplicate requests.
    /// </summary>
    private readonly SemaphoreSlim _warmUpGate = new(1, 1);

    /// <summary>
    /// Lifetime cancellation source disposed when the service shuts down.
    /// </summary>
    private readonly CancellationTokenSource _lifetimeCts = new();

    /// <summary>
    /// Synchronization object protecting bounded refresh cancellation replacement.
    /// </summary>
    private readonly object _refreshLock = new();

    /// <summary>
    /// Effective interval between bounded status checks during active warm-up.
    /// </summary>
    private readonly TimeSpan _refreshInterval = statusRefreshInterval ?? DefaultStatusRefreshInterval;

    /// <summary>
    /// Effective maximum number of bounded status checks during active warm-up.
    /// </summary>
    private readonly int _maxRefreshAttempts = Math.Clamp(maxStatusRefreshAttempts, 0, 20);

    /// <summary>
    /// Atomic guard ensuring startup warm-up is dispatched at most once per application lifetime.
    /// </summary>
    private int _startupDispatched;

    /// <summary>
    /// Active cancellation source for a bounded post-warm-up status refresh loop, if any.
    /// </summary>
    private CancellationTokenSource? _boundedRefreshCts;

    /// <summary>
    /// Backing field for <see cref="CurrentSnapshot"/>.
    /// </summary>
    private InferenceReadinessSnapshot _currentSnapshot = CreateInitialSnapshot(options);

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public InferenceReadinessSnapshot CurrentSnapshot => _currentSnapshot;

    /// <inheritdoc />
    public void StartBackgroundWarmUp()
    {
        if (Interlocked.CompareExchange(ref _startupDispatched, 1, 0) != 0)
        {
            return;
        }

        UpdateSnapshot(_currentSnapshot with
        {
            IsStartupWarmUpDispatched = true
        });

        // Fire-and-forget after yielding so application startup and first render are never blocked.
        _ = DispatchStartupWarmUpAsync();
    }

    /// <inheritdoc />
    public async Task<InferenceReadinessSnapshot> RefreshStatusAsync(CancellationToken cancellationToken = default)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeCts.Token);
        var previousSnapshot = _currentSnapshot;

        if (!options.TryGetValidatedBaseUri(out _, out var configError))
        {
            var unconfigured = BuildErrorSnapshot(
                new ApiError(ApiErrorKind.ConfigurationInvalid, configError ?? "No AutoMAUI Server address is configured."),
                previousSnapshot);
            UpdateSnapshot(unconfigured);
            return unconfigured;
        }

        UpdateSnapshot(previousSnapshot with
        {
            IsOperationInProgress = true,
            Error = null
        });

        var client = apiClientFactory();
        var result = await client.GetStatusAsync(linkedCts.Token);

        if (!result.IsSuccess)
        {
            if (result.Error!.Kind == ApiErrorKind.Canceled)
            {
                UpdateSnapshot(previousSnapshot);
                return previousSnapshot;
            }

            var errorSnapshot = BuildErrorSnapshot(result.Error, _currentSnapshot);
            UpdateSnapshot(errorSnapshot);
            return errorSnapshot;
        }

        var updated = MapFromServerResponse(
            result.Value!,
            isStartupDispatched: _currentSnapshot.IsStartupWarmUpDispatched,
            isOperationInProgress: false);

        if (!IsInProgressState(updated.State))
        {
            CancelBoundedRefresh();
        }

        UpdateSnapshot(updated);
        return updated;
    }

    /// <inheritdoc />
    public Task<InferenceReadinessSnapshot> RequestWarmUpAsync(CancellationToken cancellationToken = default) =>
        ExecuteWarmUpCoreAsync(cancellationToken);

    /// <summary>
    /// Yields immediately and invokes the one-time startup warm-up asynchronously with fault isolation.
    /// </summary>
    /// <returns>A task representing the background startup warm-up dispatch.</returns>
    private async Task DispatchStartupWarmUpAsync()
    {
        try
        {
            await Task.Yield();
            await ExecuteWarmUpCoreAsync(_lifetimeCts.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected during application shutdown.
        }
        catch (Exception)
        {
            // Never allow a best-effort startup warm-up failure to crash the host.
            var fallback = BuildErrorSnapshot(
                new ApiError(ApiErrorKind.Unexpected, "Inference warm-up could not be completed during startup."),
                _currentSnapshot);
            UpdateSnapshot(fallback);
        }
    }

    /// <summary>
    /// Executes a serialized warm-up request and starts a bounded status refresh only if the provider
    /// reports an active in-progress state (<see cref="InferenceProviderState.Starting"/> or <see cref="InferenceProviderState.LoadingModel"/>).
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the warm-up call.</param>
    /// <returns>The updated <see cref="InferenceReadinessSnapshot"/>.</returns>
    private async Task<InferenceReadinessSnapshot> ExecuteWarmUpCoreAsync(CancellationToken cancellationToken)
    {
        if (!await _warmUpGate.WaitAsync(0, cancellationToken))
        {
            return _currentSnapshot;
        }

        try
        {
            CancelBoundedRefresh();

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeCts.Token);
            var previousSnapshot = _currentSnapshot;

            if (!options.TryGetValidatedBaseUri(out _, out var configError))
            {
                var unconfigured = BuildErrorSnapshot(
                    new ApiError(ApiErrorKind.ConfigurationInvalid, configError ?? "No AutoMAUI Server address is configured."),
                    previousSnapshot);
                UpdateSnapshot(unconfigured);
                return unconfigured;
            }

            UpdateSnapshot(previousSnapshot with
            {
                State = previousSnapshot.State == InferenceProviderState.Ready
                    ? InferenceProviderState.Ready
                    : InferenceProviderState.Starting,
                IsOperationInProgress = true,
                StatusMessage = "Preparing the inference provider...",
                Error = null
            });

            var client = apiClientFactory();
            var result = await client.RequestWarmUpAsync(linkedCts.Token);

            if (!result.IsSuccess)
            {
                if (result.Error!.Kind == ApiErrorKind.Canceled)
                {
                    UpdateSnapshot(previousSnapshot);
                    return previousSnapshot;
                }

                var errorSnapshot = BuildErrorSnapshot(result.Error, _currentSnapshot);
                UpdateSnapshot(errorSnapshot);
                return errorSnapshot;
            }

            var response = result.Value!;
            var shouldRefreshBounded = IsInProgressState(response.State) &&
                                       response.SupportsStatusCheck &&
                                       _maxRefreshAttempts > 0;

            var snapshot = MapFromServerResponse(
                response,
                isStartupDispatched: _currentSnapshot.IsStartupWarmUpDispatched,
                isOperationInProgress: shouldRefreshBounded);

            UpdateSnapshot(snapshot);

            if (shouldRefreshBounded)
            {
                StartBoundedStatusRefresh();
            }

            return snapshot;
        }
        finally
        {
            _warmUpGate.Release();
        }
    }

    /// <summary>
    /// Starts a strictly bounded status refresh sequence while warm-up is actively in progress.
    /// Stops immediately upon reaching a terminal state or exhausting <see cref="_maxRefreshAttempts"/>.
    /// </summary>
    private void StartBoundedStatusRefresh()
    {
        CancellationTokenSource refreshCts;
        lock (_refreshLock)
        {
            _boundedRefreshCts?.Cancel();
            _boundedRefreshCts?.Dispose();
            refreshCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            _boundedRefreshCts = refreshCts;
        }

        _ = RunBoundedStatusRefreshAsync(refreshCts);
    }

    /// <summary>
    /// Executes bounded status checks until warm-up settles or the attempt budget is exhausted.
    /// </summary>
    /// <param name="refreshCts">The cancellation source governing this bounded refresh sequence.</param>
    /// <returns>A task representing the bounded refresh sequence.</returns>
    private async Task RunBoundedStatusRefreshAsync(CancellationTokenSource refreshCts)
    {
        var token = refreshCts.Token;

        try
        {
            for (var attempt = 0; attempt < _maxRefreshAttempts; attempt++)
            {
                if (_refreshInterval > TimeSpan.Zero)
                {
                    await Task.Delay(_refreshInterval, token);
                }

                token.ThrowIfCancellationRequested();

                var client = apiClientFactory();
                var result = await client.GetStatusAsync(token);

                if (!result.IsSuccess)
                {
                    if (result.Error!.Kind == ApiErrorKind.Canceled)
                    {
                        return;
                    }

                    UpdateSnapshot(BuildErrorSnapshot(result.Error, _currentSnapshot));
                    return;
                }

                var response = result.Value!;
                var stillInProgress = IsInProgressState(response.State) && attempt < _maxRefreshAttempts - 1;

                UpdateSnapshot(MapFromServerResponse(
                    response,
                    isStartupDispatched: _currentSnapshot.IsStartupWarmUpDispatched,
                    isOperationInProgress: stillInProgress));

                if (!IsInProgressState(response.State))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Canceled by a newer operation or service disposal.
        }
        finally
        {
            if (_currentSnapshot.IsOperationInProgress && !token.IsCancellationRequested)
            {
                UpdateSnapshot(_currentSnapshot with { IsOperationInProgress = false });
            }
        }
    }

    /// <summary>
    /// Cancels any active bounded status refresh sequence.
    /// </summary>
    private void CancelBoundedRefresh()
    {
        lock (_refreshLock)
        {
            if (_boundedRefreshCts is not null)
            {
                _boundedRefreshCts.Cancel();
                _boundedRefreshCts.Dispose();
                _boundedRefreshCts = null;
            }
        }
    }

    /// <summary>
    /// Creates the initial readiness snapshot prior to startup warm-up dispatch.
    /// </summary>
    /// <param name="options">The configured server API options.</param>
    /// <returns>The initial <see cref="InferenceReadinessSnapshot"/>.</returns>
    private static InferenceReadinessSnapshot CreateInitialSnapshot(ServerApiOptions options)
    {
        if (!options.TryGetValidatedBaseUri(out _, out var validationError))
        {
            return new InferenceReadinessSnapshot(
                State: InferenceProviderState.Unavailable,
                HasServerResponse: false,
                IsStartupWarmUpDispatched: false,
                IsOperationInProgress: false,
                StatusMessage: validationError ?? "No AutoMAUI Server address is configured.");
        }

        return new InferenceReadinessSnapshot(
            State: InferenceProviderState.Stopped,
            HasServerResponse: false,
            IsStartupWarmUpDispatched: false,
            IsOperationInProgress: false,
            StatusMessage: "Inference provider has not been checked yet.");
    }

    /// <summary>
    /// Maps a server <see cref="InferenceStatusResponse"/> into an <see cref="InferenceReadinessSnapshot"/>.
    /// </summary>
    /// <param name="response">The server response DTO.</param>
    /// <param name="isStartupDispatched">Whether startup warm-up was dispatched.</param>
    /// <param name="isOperationInProgress">Whether a bounded status refresh remains active.</param>
    /// <returns>The mapped <see cref="InferenceReadinessSnapshot"/>.</returns>
    private static InferenceReadinessSnapshot MapFromServerResponse(
        InferenceStatusResponse response,
        bool isStartupDispatched,
        bool isOperationInProgress)
    {
        var message = BuildUserMessage(response.State, response.Message);

        return new InferenceReadinessSnapshot(
            State: response.State,
            HasServerResponse: true,
            IsStartupWarmUpDispatched: isStartupDispatched,
            IsOperationInProgress: isOperationInProgress,
            StatusMessage: message,
            ProviderName: response.ProviderName,
            ModelId: response.ModelId,
            SupportsStructuredJson: response.SupportsStructuredJson,
            SupportsWarmUp: response.SupportsWarmUp,
            SupportsStatusCheck: response.SupportsStatusCheck,
            LastTransitionAtUtc: response.LastTransitionAtUtc,
            LastUpdatedAtUtc: DateTimeOffset.UtcNow,
            Error: null);
    }

    /// <summary>
    /// Maps a failed client-to-server <see cref="ApiError"/> into a safe readiness snapshot.
    /// </summary>
    /// <param name="error">The structured API error.</param>
    /// <param name="previous">The prior snapshot whose startup flag should be preserved.</param>
    /// <returns>The failure <see cref="InferenceReadinessSnapshot"/>.</returns>
    private static InferenceReadinessSnapshot BuildErrorSnapshot(
        ApiError error,
        InferenceReadinessSnapshot previous)
    {
        var state = error.Kind is
            ApiErrorKind.ConfigurationInvalid or
            ApiErrorKind.NetworkUnavailable or
            ApiErrorKind.ConnectionRefused or
            ApiErrorKind.Timeout or
            ApiErrorKind.ServiceUnavailable
            ? InferenceProviderState.Unavailable
            : InferenceProviderState.Failed;

        var message = state == InferenceProviderState.Unavailable
            ? $"{error.UserMessage} {UnavailableReconnectGuidance}"
            : error.UserMessage;

        return new InferenceReadinessSnapshot(
            State: state,
            HasServerResponse: false,
            IsStartupWarmUpDispatched: previous.IsStartupWarmUpDispatched,
            IsOperationInProgress: false,
            StatusMessage: message,
            ProviderName: previous.ProviderName,
            ModelId: previous.ModelId,
            SupportsStructuredJson: previous.SupportsStructuredJson,
            SupportsWarmUp: previous.SupportsWarmUp,
            SupportsStatusCheck: previous.SupportsStatusCheck,
            LastTransitionAtUtc: previous.LastTransitionAtUtc,
            LastUpdatedAtUtc: DateTimeOffset.UtcNow,
            Error: error);
    }

    /// <summary>
    /// Builds a safe, meaningful en-US message for each server-reported <see cref="InferenceProviderState"/>.
    /// </summary>
    /// <param name="state">The server-reported provider state.</param>
    /// <param name="serverMessage">Optional safe diagnostic message from the server.</param>
    /// <returns>A safe end-user status message.</returns>
    private static string BuildUserMessage(InferenceProviderState state, string? serverMessage)
    {
        var safeServerMessage = string.IsNullOrWhiteSpace(serverMessage) ? null : serverMessage.Trim();

        return state switch
        {
            InferenceProviderState.Stopped =>
                safeServerMessage ?? "The inference provider is idle and has not been warmed up yet.",
            InferenceProviderState.Starting =>
                safeServerMessage ?? "Preparing the inference provider in the background...",
            InferenceProviderState.LoadingModel =>
                safeServerMessage ?? "Loading the configured language model...",
            InferenceProviderState.Ready =>
                safeServerMessage ?? "Inference provider is ready to generate workflow proposals.",
            InferenceProviderState.Unavailable =>
                safeServerMessage is not null
                    ? $"{safeServerMessage} {UnavailableReconnectGuidance}"
                    : UnavailableReconnectGuidance,
            InferenceProviderState.Failed =>
                safeServerMessage ?? "Inference warm-up failed. Review provider availability and try again.",
            _ => "Inference provider status is unknown."
        };
    }

    /// <summary>
    /// Determines whether the given <see cref="InferenceProviderState"/> represents an active warm-up transition.
    /// </summary>
    /// <param name="state">The provider state.</param>
    /// <returns><see langword="true"/> for <see cref="InferenceProviderState.Starting"/> or <see cref="InferenceProviderState.LoadingModel"/>.</returns>
    private static bool IsInProgressState(InferenceProviderState state) =>
        state is InferenceProviderState.Starting or InferenceProviderState.LoadingModel;

    /// <summary>
    /// Updates <see cref="_currentSnapshot"/> and notifies subscribers.
    /// </summary>
    /// <param name="snapshot">The updated snapshot.</param>
    private void UpdateSnapshot(InferenceReadinessSnapshot snapshot)
    {
        _currentSnapshot = snapshot;
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CancelBoundedRefresh();
        _lifetimeCts.Cancel();
        _lifetimeCts.Dispose();
        _warmUpGate.Dispose();
    }
}
