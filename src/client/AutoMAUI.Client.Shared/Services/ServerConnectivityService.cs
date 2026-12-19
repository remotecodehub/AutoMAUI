using AutoMAUI.Client.Shared.Api.Clients;
using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Evaluates on-demand AutoMAUI Server connectivity using the established <c>/health/live</c> and <c>/health/ready</c> endpoints.
/// </summary>
/// <param name="healthApiClient">The typed health API client.</param>
/// <param name="options">The configured server API options.</param>
public sealed class ServerConnectivityService(
    IServerHealthApiClient healthApiClient,
    ServerApiOptions options) : IServerConnectivityService, IDisposable
{
    /// <summary>
    /// Serializes manual connectivity checks to avoid overlapping duplicate probes.
    /// </summary>
    private readonly SemaphoreSlim _checkGate = new(1, 1);

    /// <summary>
    /// Backing field for <see cref="CurrentSnapshot"/>.
    /// </summary>
    private ServerConnectivitySnapshot _currentSnapshot = CreateInitialSnapshot(options);

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public ServerConnectivitySnapshot CurrentSnapshot => _currentSnapshot;

    /// <inheritdoc />
    public async Task<ServerConnectivitySnapshot> CheckConnectivityAsync(CancellationToken cancellationToken = default)
    {
        var acquired = await _checkGate.WaitAsync(0, cancellationToken);
        if (!acquired)
        {
            return _currentSnapshot;
        }

        try
        {
            var previousSnapshot = _currentSnapshot;
            var configuredAddress = options.GetSafeDisplayAddress();
            var previousSuccess = _currentSnapshot.LastSuccessfulCheckAtUtc;

            if (!options.TryGetValidatedBaseUri(out _, out var configError))
            {
                var notConfigured = new ServerConnectivitySnapshot(
                    State: ServerConnectivityState.NotConfigured,
                    ConfiguredAddress: configuredAddress,
                    StatusSummary: configError ?? "No AutoMAUI Server address is configured.",
                    LastCheckedAtUtc: DateTimeOffset.UtcNow,
                    LastSuccessfulCheckAtUtc: previousSuccess,
                    Error: new ApiError(ApiErrorKind.ConfigurationInvalid, configError ?? "Server address is not configured."));

                UpdateSnapshot(notConfigured);
                return notConfigured;
            }

            UpdateSnapshot(_currentSnapshot with
            {
                State = ServerConnectivityState.Checking,
                ConfiguredAddress = configuredAddress,
                StatusSummary = "Checking AutoMAUI Server health endpoints...",
                Error = null
            });

            var liveResult = await healthApiClient.GetLiveAsync(cancellationToken);
            var checkedAt = DateTimeOffset.UtcNow;

            if (!liveResult.IsSuccess)
            {
                if (liveResult.Error!.Kind == ApiErrorKind.Canceled)
                {
                    UpdateSnapshot(previousSnapshot);
                    return previousSnapshot;
                }

                var failedSnapshot = BuildFailureSnapshot(
                    liveResult.Error!,
                    configuredAddress,
                    checkedAt,
                    previousSuccess,
                    liveHealth: null,
                    readyHealth: null);

                UpdateSnapshot(failedSnapshot);
                return failedSnapshot;
            }

            var readyResult = await healthApiClient.GetReadyAsync(cancellationToken);
            checkedAt = DateTimeOffset.UtcNow;

            if (!readyResult.IsSuccess)
            {
                var error = readyResult.Error!;
                if (error.Kind == ApiErrorKind.Canceled)
                {
                    UpdateSnapshot(previousSnapshot);
                    return previousSnapshot;
                }
                var state = error.Kind == ApiErrorKind.ServiceUnavailable
                    ? ServerConnectivityState.Degraded
                    : MapErrorToState(error.Kind);

                var summary = state == ServerConnectivityState.Degraded
                    ? "The server is reachable, but its readiness probe reported that it is not ready."
                    : error.UserMessage;

                var readyFailure = new ServerConnectivitySnapshot(
                    State: state,
                    ConfiguredAddress: configuredAddress,
                    StatusSummary: summary,
                    LastCheckedAtUtc: checkedAt,
                    LastSuccessfulCheckAtUtc: previousSuccess,
                    LiveHealth: liveResult.Value,
                    ReadyHealth: null,
                    Error: error);

                UpdateSnapshot(readyFailure);
                return readyFailure;
            }

            var liveHealth = liveResult.Value!;
            var readyHealth = readyResult.Value!;
            var isHealthy = IsHealthyStatus(liveHealth.Status) && IsHealthyStatus(readyHealth.Status);

            var connectedSnapshot = new ServerConnectivitySnapshot(
                State: isHealthy ? ServerConnectivityState.Connected : ServerConnectivityState.Degraded,
                ConfiguredAddress: configuredAddress,
                StatusSummary: isHealthy
                    ? $"Connected to {readyHealth.Service}."
                    : $"Connected to {readyHealth.Service}, but reported status is {readyHealth.Status}.",
                LastCheckedAtUtc: checkedAt,
                LastSuccessfulCheckAtUtc: checkedAt,
                LiveHealth: liveHealth,
                ReadyHealth: readyHealth,
                Error: null);

            UpdateSnapshot(connectedSnapshot);
            return connectedSnapshot;
        }
        finally
        {
            _checkGate.Release();
        }
    }

    /// <summary>
    /// Creates the initial connectivity snapshot before any check has been performed.
    /// </summary>
    /// <param name="options">The configured server API options.</param>
    /// <returns>The initial <see cref="ServerConnectivitySnapshot"/>.</returns>
    private static ServerConnectivitySnapshot CreateInitialSnapshot(ServerApiOptions options)
    {
        var configuredAddress = options.GetSafeDisplayAddress();
        if (!options.TryGetValidatedBaseUri(out _, out var validationError))
        {
            return new ServerConnectivitySnapshot(
                State: ServerConnectivityState.NotConfigured,
                ConfiguredAddress: configuredAddress,
                StatusSummary: validationError ?? "No AutoMAUI Server address is configured.");
        }

        return new ServerConnectivitySnapshot(
            State: ServerConnectivityState.Unknown,
            ConfiguredAddress: configuredAddress,
            StatusSummary: "Connectivity has not been checked yet.");
    }

    /// <summary>
    /// Builds a failure snapshot from a failed health probe result.
    /// </summary>
    /// <param name="error">The structured API error.</param>
    /// <param name="configuredAddress">The sanitized server address.</param>
    /// <param name="checkedAt">The UTC timestamp of the check.</param>
    /// <param name="previousSuccess">The previous successful check timestamp, if any.</param>
    /// <param name="liveHealth">Optional live health payload.</param>
    /// <param name="readyHealth">Optional ready health payload.</param>
    /// <returns>The failure <see cref="ServerConnectivitySnapshot"/>.</returns>
    private static ServerConnectivitySnapshot BuildFailureSnapshot(
        ApiError error,
        string configuredAddress,
        DateTimeOffset checkedAt,
        DateTimeOffset? previousSuccess,
        ServerHealthResponse? liveHealth,
        ServerHealthResponse? readyHealth)
    {
        var state = MapErrorToState(error.Kind);
        return new ServerConnectivitySnapshot(
            State: state,
            ConfiguredAddress: configuredAddress,
            StatusSummary: error.UserMessage,
            LastCheckedAtUtc: checkedAt,
            LastSuccessfulCheckAtUtc: previousSuccess,
            LiveHealth: liveHealth,
            ReadyHealth: readyHealth,
            Error: error);
    }

    /// <summary>
    /// Maps an <see cref="ApiErrorKind"/> to a user-facing <see cref="ServerConnectivityState"/>.
    /// </summary>
    /// <param name="kind">The API error category.</param>
    /// <returns>The corresponding connectivity state.</returns>
    private static ServerConnectivityState MapErrorToState(ApiErrorKind kind) => kind switch
    {
        ApiErrorKind.ConfigurationInvalid => ServerConnectivityState.NotConfigured,
        ApiErrorKind.Timeout => ServerConnectivityState.Timeout,
        ApiErrorKind.NetworkUnavailable or ApiErrorKind.ConnectionRefused or ApiErrorKind.ServiceUnavailable =>
            ServerConnectivityState.Unavailable,
        _ => ServerConnectivityState.Error
    };

    /// <summary>
    /// Checks whether a server health status string indicates a healthy state.
    /// </summary>
    /// <param name="status">The status string returned by the server.</param>
    /// <returns><see langword="true"/> when the status is <c>Healthy</c>; otherwise <see langword="false"/>.</returns>
    private static bool IsHealthyStatus(string? status) =>
        string.Equals(status, "Healthy", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Updates <see cref="_currentSnapshot"/> and notifies subscribers.
    /// </summary>
    /// <param name="snapshot">The new connectivity snapshot.</param>
    private void UpdateSnapshot(ServerConnectivitySnapshot snapshot)
    {
        _currentSnapshot = snapshot;
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _checkGate.Dispose();
    }
}
