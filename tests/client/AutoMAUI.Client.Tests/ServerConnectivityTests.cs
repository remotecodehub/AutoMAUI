using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies connectivity state transitions, retry recovery, and offline rendering of <see cref="ServerStatus"/>.
/// </summary>
public sealed class ServerConnectivityTests : IAsyncLifetime
{
    /// <summary>
    /// Isolated bUnit context disposed asynchronously for MudBlazor services.
    /// </summary>
    private readonly BunitContext _context = new();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that <see cref="ServerConnectivityService"/> transitions from unavailable to connected on manual retry.
    /// </summary>
    [Fact]
    public async Task ConnectivityService_TransitionsFromUnavailableToConnectedOnRetry()
    {
        var options = new ServerApiOptions { BaseAddress = "https://api.automaui.test/" };
        var fakeHealth = new FakeServerHealthApiClient
        {
            LiveResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.ConnectionRefused, "Connection refused.")),
            ReadyResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.ConnectionRefused, "Connection refused."))
        };

        using var service = new ServerConnectivityService(fakeHealth, options);
        var observedStates = new List<ServerConnectivityState>();
        service.Changed += () => observedStates.Add(service.CurrentSnapshot.State);

        var first = await service.CheckConnectivityAsync();
        Assert.Equal(ServerConnectivityState.Unavailable, first.State);
        Assert.Null(first.LastSuccessfulCheckAtUtc);

        fakeHealth.LiveResult = ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("self"));
        fakeHealth.ReadyResult = ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("readiness"));

        var second = await service.CheckConnectivityAsync();
        Assert.Equal(ServerConnectivityState.Connected, second.State);
        Assert.NotNull(second.LastSuccessfulCheckAtUtc);
        Assert.Contains(ServerConnectivityState.Checking, observedStates);
        Assert.Equal(ServerConnectivityState.Connected, observedStates[^1]);
    }

    /// <summary>
    /// Verifies that a reachable server whose readiness probe returns HTTP 503 reports <see cref="ServerConnectivityState.Degraded"/>.
    /// </summary>
    [Fact]
    public async Task ConnectivityService_LiveHealthyAndReadyUnavailable_ReportsDegraded()
    {
        var options = new ServerApiOptions { BaseAddress = "https://api.automaui.test/" };
        var fakeHealth = new FakeServerHealthApiClient
        {
            LiveResult = ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("self")),
            ReadyResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.ServiceUnavailable, "Database is initializing.", StatusCode: 503))
        };

        using var service = new ServerConnectivityService(fakeHealth, options);
        var snapshot = await service.CheckConnectivityAsync();

        Assert.Equal(ServerConnectivityState.Degraded, snapshot.State);
        Assert.NotNull(snapshot.LiveHealth);
        Assert.Null(snapshot.ReadyHealth);
    }

    /// <summary>
    /// Verifies that <see cref="ServerStatus"/> renders configured address, error state on timeout,
    /// and recovers when the user triggers a manual retry.
    /// </summary>
    [Fact]
    public void ServerStatusPage_DisplaysTimeoutAndRecoversOnRetry()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        var fakeHealth = new FakeServerHealthApiClient
        {
            LiveResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.Timeout, "The request timed out after 5 seconds.")),
            ReadyResult = ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("readiness"))
        };

        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor());
        _context.Services.AddAutoMauiClientShared(
            configure: options => options.HostName = "Test Host",
            configureApi: apiOptions => apiOptions.BaseAddress = "https://api.automaui.test/");
        _context.Services.AddSingleton<IServerHealthApiClient>(fakeHealth);

        var cut = _context.Render<ServerStatus>();

        Assert.Equal("https://api.automaui.test", cut.Find("[data-testid='server-address']").TextContent.Trim());
        Assert.Contains("Timed out", cut.Find("[data-testid='connectivity-state']").TextContent);
        Assert.NotNull(cut.Find("[data-testid='error-state']"));

        fakeHealth.LiveResult = ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("self"));

        cut.Find("[data-testid='check-connectivity-button']").Click();

        Assert.Contains("Connected", cut.Find("[data-testid='connectivity-state']").TextContent);
        Assert.NotNull(cut.Find("[data-testid='health-details-panel']"));
        Assert.Contains("/health/live", cut.Markup);
        Assert.Contains("/health/ready", cut.Markup);
    }

    /// <summary>
    /// Verifies that <see cref="ServerStatus"/> renders the loading state while a probe is in flight
    /// and transitions to connected once the probe completes.
    /// </summary>
    [Fact]
    public async Task ServerStatusPage_RendersLoadingStateThenConnected()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        var liveGate = new TaskCompletionSource<ApiResult<ServerHealthResponse>>();
        var fakeHealth = new DeferredServerHealthApiClient(
            () => liveGate.Task,
            () => Task.FromResult(ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("readiness"))));

        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Web", "Browser (WebAssembly)"));
        _context.Services.AddAutoMauiClientShared(
            configure: options => options.HostName = "WebAssembly",
            configureApi: apiOptions => apiOptions.BaseAddress = "http://192.168.3.2:5055/");
        _context.Services.AddSingleton<IServerHealthApiClient>(fakeHealth);

        var cut = _context.Render<ServerStatus>();

        Assert.Contains("Checking", cut.Find("[data-testid='connectivity-state']").TextContent);
        Assert.NotNull(cut.Find("[data-testid='loading-state']"));

        liveGate.SetResult(ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("self")));
        await cut.InvokeAsync(() => Task.CompletedTask);

        Assert.Contains("Connected", cut.Find("[data-testid='connectivity-state']").TextContent);
    }

    /// <summary>
    /// Verifies that HTTP 500 errors and network failures are surfaced distinctly by <see cref="ServerConnectivityService"/>.
    /// </summary>
    [Fact]
    public async Task ConnectivityService_HandlesHttpErrorAndNetworkFailure()
    {
        var options = new ServerApiOptions { BaseAddress = "http://192.168.3.2:5055/" };
        var fakeHealth = new FakeServerHealthApiClient
        {
            LiveResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.ServerError, "Internal server error.", StatusCode: 500))
        };

        using var service = new ServerConnectivityService(fakeHealth, options);

        var httpFailure = await service.CheckConnectivityAsync();
        Assert.Equal(ServerConnectivityState.Error, httpFailure.State);
        Assert.Equal(500, httpFailure.Error?.StatusCode);

        fakeHealth.LiveResult = ApiResult<ServerHealthResponse>.Failure(
            new ApiError(ApiErrorKind.NetworkUnavailable, "Unable to reach server."));

        var networkFailure = await service.CheckConnectivityAsync();
        Assert.Equal(ServerConnectivityState.Unavailable, networkFailure.State);
    }

    /// <summary>
    /// Verifies that canceling an in-flight probe (such as navigating away) restores the previous state
    /// instead of leaving the connectivity service in an error state.
    /// </summary>
    [Fact]
    public async Task ConnectivityService_WhenCanceled_RestoresPreviousSnapshot()
    {
        var options = new ServerApiOptions { BaseAddress = "http://192.168.3.2:5055/" };
        var fakeHealth = new FakeServerHealthApiClient
        {
            LiveResult = ApiResult<ServerHealthResponse>.Failure(
                new ApiError(ApiErrorKind.Canceled, "The request was canceled."))
        };

        using var service = new ServerConnectivityService(fakeHealth, options);
        var snapshot = await service.CheckConnectivityAsync();

        Assert.Equal(ServerConnectivityState.Unknown, snapshot.State);
        Assert.Null(snapshot.Error);
    }

    /// <summary>
    /// Creates a healthy <see cref="ServerHealthResponse"/> test fixture.
    /// </summary>
    /// <param name="checkName">The check key name.</param>
    /// <returns>A healthy <see cref="ServerHealthResponse"/>.</returns>
    private static ServerHealthResponse CreateHealthyResponse(string checkName) =>
        new(
            Service: "AutoMAUI.Server",
            Status: "Healthy",
            TotalDurationMs: 1.5,
            Checks: new Dictionary<string, ServerHealthCheckEntry>
            {
                [checkName] = new("Healthy", "OK", 0.5)
            });

    /// <summary>
    /// Controllable offline double for <see cref="IServerHealthApiClient"/>.
    /// </summary>
    private sealed class FakeServerHealthApiClient : IServerHealthApiClient
    {
        /// <summary>
        /// Gets or sets the result returned by <see cref="GetLiveAsync"/>.
        /// </summary>
        public ApiResult<ServerHealthResponse> LiveResult { get; set; } =
            ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("self"));

        /// <summary>
        /// Gets or sets the result returned by <see cref="GetReadyAsync"/>.
        /// </summary>
        public ApiResult<ServerHealthResponse> ReadyResult { get; set; } =
            ApiResult<ServerHealthResponse>.Success(CreateHealthyResponse("readiness"));

        /// <inheritdoc />
        public Task<ApiResult<ServerHealthResponse>> GetLiveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(LiveResult);

        /// <inheritdoc />
        public Task<ApiResult<ServerHealthResponse>> GetReadyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ReadyResult);
    }

    /// <summary>
    /// Asynchronous delegate-backed double for <see cref="IServerHealthApiClient"/> used to verify loading states.
    /// </summary>
    /// <param name="liveFactory">Delegate producing the liveness probe task.</param>
    /// <param name="readyFactory">Delegate producing the readiness probe task.</param>
    private sealed class DeferredServerHealthApiClient(
        Func<Task<ApiResult<ServerHealthResponse>>> liveFactory,
        Func<Task<ApiResult<ServerHealthResponse>>> readyFactory) : IServerHealthApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<ServerHealthResponse>> GetLiveAsync(CancellationToken cancellationToken = default) =>
            liveFactory();

        /// <inheritdoc />
        public Task<ApiResult<ServerHealthResponse>> GetReadyAsync(CancellationToken cancellationToken = default) =>
            readyFactory();
    }
}
