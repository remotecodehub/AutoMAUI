using AutoMAUI.Client.Core.Services;
using System.Net;
using System.Text;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Shared.Components;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies typed inference API calls, non-blocking startup warm-up orchestration,
/// duplicate invocation protection, bounded status refresh, and MudBlazor UI rendering.
/// </summary>
public sealed class InferenceReadinessTests : IAsyncLifetime
{
    /// <summary>
    /// Default valid test server options.
    /// </summary>
    private static readonly ServerApiOptions ValidOptions = new()
    {
        BaseAddress = "http://192.168.3.2:5055/",
        RequestTimeoutSeconds = 5,
        HealthCheckTimeoutSeconds = 2
    };

    /// <summary>
    /// Isolated bUnit context disposed asynchronously for MudBlazor services.
    /// </summary>
    private readonly BunitContext _context = new();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that <see cref="InferenceApiClient"/> targets exact status and warm-up routes
    /// and handles both HTTP 200 and HTTP 202 responses.
    /// </summary>
    [Fact]
    public async Task InferenceApiClient_HandlesStatusAndWarmUpHttp200And202()
    {
        var callIndex = 0;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            callIndex++;
            if (callIndex == 1)
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, CreateStatusJson("Stopped", "Idle.")));
            }

            if (callIndex == 2)
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.Accepted, CreateStatusJson("LoadingModel", "Loading weights.")));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, CreateStatusJson("Ready", "Model ready.")));
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new InferenceApiClient(httpClient, ValidOptions);

        var status = await client.GetStatusAsync();
        var acceptedWarmUp = await client.RequestWarmUpAsync();
        var readyWarmUp = await client.RequestWarmUpAsync();

        Assert.True(status.IsSuccess);
        Assert.Equal(InferenceProviderState.Stopped, status.Value!.State);
        Assert.Equal("http://192.168.3.2:5055/api/inference/status", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);

        Assert.True(acceptedWarmUp.IsSuccess);
        Assert.Equal(InferenceProviderState.LoadingModel, acceptedWarmUp.Value!.State);
        Assert.Equal("http://192.168.3.2:5055/api/inference/warmup?wait=false", handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);

        Assert.True(readyWarmUp.IsSuccess);
        Assert.Equal(InferenceProviderState.Ready, readyWarmUp.Value!.State);
    }

    /// <summary>
    /// Verifies that <see cref="InferenceApiClient"/> propagates caller cancellation and enforces timeouts.
    /// </summary>
    [Fact]
    public async Task InferenceApiClient_HandlesTimeoutAndCancellation()
    {
        var shortTimeoutOptions = new ServerApiOptions
        {
            BaseAddress = "http://192.168.3.2:5055/",
            RequestTimeoutSeconds = 1
        };

        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return JsonResponse(HttpStatusCode.OK, CreateStatusJson("Ready"));
        });

        using var httpClient = new HttpClient(slowHandler) { BaseAddress = new Uri(shortTimeoutOptions.BaseAddress) };
        var client = new InferenceApiClient(httpClient, shortTimeoutOptions);

        var timeoutResult = await client.RequestWarmUpAsync();
        Assert.False(timeoutResult.IsSuccess);
        Assert.Equal(ApiErrorKind.Timeout, timeoutResult.Error!.Kind);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var canceledResult = await client.GetStatusAsync(cts.Token);
        Assert.False(canceledResult.IsSuccess);
        Assert.Equal(ApiErrorKind.Canceled, canceledResult.Error!.Kind);
    }

    /// <summary>
    /// Verifies that <see cref="InferenceReadinessService.StartBackgroundWarmUp"/> returns immediately without blocking
    /// and ignores duplicate startup or resume invocations.
    /// </summary>
    [Fact]
    public async Task StartBackgroundWarmUp_IsNonBlockingAndDeduplicatesRepeatedInvocations()
    {
        var warmUpGate = new TaskCompletionSource<ApiResult<InferenceStatusResponse>>();
        var fakeClient = new FakeInferenceApiClient
        {
            WarmUpHandler = _ => warmUpGate.Task
        };

        using var service = new InferenceReadinessService(
            () => fakeClient,
            ValidOptions,
            statusRefreshInterval: TimeSpan.FromMilliseconds(10),
            maxStatusRefreshAttempts: 2);

        // Multiple startup / resume calls must return synchronously without awaiting the slow warm-up.
        service.StartBackgroundWarmUp();
        service.StartBackgroundWarmUp();
        service.StartBackgroundWarmUp();

        Assert.True(service.CurrentSnapshot.IsStartupWarmUpDispatched);

        // Allow the yielded background dispatch to invoke the client.
        await Task.Delay(50);
        Assert.Equal(1, fakeClient.WarmUpCallCount);

        warmUpGate.SetResult(ApiResult<InferenceStatusResponse>.Success(
            CreateStatusDto(InferenceProviderState.Ready, "Ready.")));

        await WaitUntilAsync(() => service.CurrentSnapshot.State == InferenceProviderState.Ready);
        Assert.Equal(1, fakeClient.WarmUpCallCount);
        Assert.Equal(InferenceProviderState.Ready, service.CurrentSnapshot.State);
    }

    /// <summary>
    /// Verifies that an HTTP 202 in-progress warm-up triggers a strictly bounded status refresh
    /// that stops as soon as the provider reaches <see cref="InferenceProviderState.Ready"/>.
    /// </summary>
    [Fact]
    public async Task RequestWarmUp_WhenLoadingModel_PerformsBoundedStatusRefreshUntilReady()
    {
        var statusCall = 0;
        var fakeClient = new FakeInferenceApiClient
        {
            WarmUpHandler = _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                CreateStatusDto(InferenceProviderState.LoadingModel, "Loading model..."))),
            StatusHandler = _ =>
            {
                statusCall++;
                var state = statusCall >= 2 ? InferenceProviderState.Ready : InferenceProviderState.LoadingModel;
                return Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                    CreateStatusDto(state, state == InferenceProviderState.Ready ? "Model loaded." : "Still loading...")));
            }
        };

        using var service = new InferenceReadinessService(
            () => fakeClient,
            ValidOptions,
            statusRefreshInterval: TimeSpan.FromMilliseconds(10),
            maxStatusRefreshAttempts: 5);

        var initial = await service.RequestWarmUpAsync();
        Assert.Equal(InferenceProviderState.LoadingModel, initial.State);

        await WaitUntilAsync(() => service.CurrentSnapshot.State == InferenceProviderState.Ready);
        Assert.Equal(2, fakeClient.StatusCallCount);
        Assert.False(service.CurrentSnapshot.IsOperationInProgress);
    }

    /// <summary>
    /// Verifies that unavailable providers surface clear interactive-reconnect guidance
    /// and that failed warm-ups preserve safe failure state.
    /// </summary>
    [Fact]
    public async Task RequestWarmUp_UnavailableAndFailedStates_SurfaceSafeGuidance()
    {
        var fakeClient = new FakeInferenceApiClient
        {
            WarmUpHandler = _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                CreateStatusDto(InferenceProviderState.Unavailable, "Remote endpoint unreachable.")))
        };

        using var service = new InferenceReadinessService(
            () => fakeClient,
            ValidOptions,
            statusRefreshInterval: TimeSpan.FromMilliseconds(10),
            maxStatusRefreshAttempts: 1);

        var unavailable = await service.RequestWarmUpAsync();
        Assert.Equal(InferenceProviderState.Unavailable, unavailable.State);
        Assert.Contains("Google Colab", unavailable.StatusMessage);
        Assert.Contains("interactive flow", unavailable.StatusMessage);

        fakeClient.WarmUpHandler = _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
            CreateStatusDto(InferenceProviderState.Failed, "Model initialization failed.")));

        var failed = await service.RequestWarmUpAsync();
        Assert.Equal(InferenceProviderState.Failed, failed.State);
        Assert.Contains("Model initialization failed.", failed.StatusMessage);
    }

    /// <summary>
    /// Verifies that <see cref="InferenceReadinessCard"/> reflects lifecycle changes and supports user-initiated retry.
    /// </summary>
    [Fact]
    public void InferenceReadinessCard_ReflectsStatesAndRetriesWarmUp()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        var fakeClient = new FakeInferenceApiClient
        {
            WarmUpHandler = _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                CreateStatusDto(InferenceProviderState.Ready, "Provider ready.")))
        };

        using var readinessService = new InferenceReadinessService(
            () => fakeClient,
            ValidOptions,
            statusRefreshInterval: TimeSpan.FromMilliseconds(10),
            maxStatusRefreshAttempts: 1);

        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Web", "Browser (WebAssembly)"));
        _context.Services.AddAutoMauiClientShared(
            configure: options => options.HostName = "WebAssembly",
            configureApi: apiOptions => apiOptions.BaseAddress = ValidOptions.BaseAddress);
        _context.Services.AddSingleton<IInferenceReadinessService>(readinessService);

        var cut = _context.Render<InferenceReadinessCard>();

        Assert.Contains("Stopped", cut.Find("[data-testid='inference-state-chip']").TextContent);

        cut.Find("[data-testid='inference-retry-button']").Click();

        Assert.Contains("Ready", cut.Find("[data-testid='inference-state-chip']").TextContent);
        Assert.Contains("TestProvider", cut.Find("[data-testid='inference-provider-name']").TextContent);
        Assert.Contains("test-model.gguf", cut.Find("[data-testid='inference-model-id']").TextContent);
        Assert.Equal(1, fakeClient.WarmUpCallCount);
    }

    /// <summary>
    /// Polls a deterministic in-memory condition until it becomes true or times out.
    /// </summary>
    /// <param name="predicate">The condition to await.</param>
    /// <returns>A task that completes when <paramref name="predicate"/> is satisfied.</returns>
    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        for (var i = 0; i < 100; i++)
        {
            if (predicate())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(predicate(), "Timed out waiting for expected inference state transition.");
    }

    /// <summary>
    /// Builds a sample <see cref="InferenceStatusResponse"/> DTO.
    /// </summary>
    /// <param name="state">The provider state.</param>
    /// <param name="message">The optional safe message.</param>
    /// <returns>The constructed <see cref="InferenceStatusResponse"/>.</returns>
    private static InferenceStatusResponse CreateStatusDto(InferenceProviderState state, string? message = null) =>
        new(
            ProviderName: "TestProvider",
            State: state,
            ModelId: "test-model.gguf",
            SupportsStructuredJson: true,
            SupportsWarmUp: true,
            SupportsStatusCheck: true,
            LastTransitionAtUtc: DateTimeOffset.UtcNow,
            Message: message);

    /// <summary>
    /// Builds a sample JSON string matching <c>AutoMAUI.Server</c>'s <see cref="InferenceStatusResponse"/>.
    /// </summary>
    /// <param name="state">The string enum state.</param>
    /// <param name="message">The optional safe message.</param>
    /// <returns>A raw JSON string.</returns>
    private static string CreateStatusJson(string state, string? message = null) =>
        $$"""
        {
          "providerName": "TestProvider",
          "state": "{{state}}",
          "modelId": "test-model.gguf",
          "supportsStructuredJson": true,
          "supportsWarmUp": true,
          "supportsStatusCheck": true,
          "lastTransitionAtUtc": "2026-12-19T11:00:00Z",
          "message": "{{message ?? "OK"}}"
        }
        """;

    /// <summary>
    /// Creates an <see cref="HttpResponseMessage"/> carrying UTF-8 JSON content.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="json">The JSON body.</param>
    /// <returns>The constructed <see cref="HttpResponseMessage"/>.</returns>
    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    /// <summary>
    /// Deterministic offline fake for <see cref="IInferenceApiClient"/>.
    /// </summary>
    private sealed class FakeInferenceApiClient : IInferenceApiClient
    {
        /// <summary>
        /// Gets the number of <see cref="GetStatusAsync"/> calls made.
        /// </summary>
        public int StatusCallCount { get; private set; }

        /// <summary>
        /// Gets the number of <see cref="RequestWarmUpAsync"/> calls made.
        /// </summary>
        public int WarmUpCallCount { get; private set; }

        /// <summary>
        /// Gets or sets the handler delegate for <see cref="GetStatusAsync"/>.
        /// </summary>
        public Func<CancellationToken, Task<ApiResult<InferenceStatusResponse>>> StatusHandler { get; set; } =
            _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                CreateStatusDto(InferenceProviderState.Stopped)));

        /// <summary>
        /// Gets or sets the handler delegate for <see cref="RequestWarmUpAsync"/>.
        /// </summary>
        public Func<CancellationToken, Task<ApiResult<InferenceStatusResponse>>> WarmUpHandler { get; set; } =
            _ => Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                CreateStatusDto(InferenceProviderState.Ready)));

        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default)
        {
            StatusCallCount++;
            return StatusHandler(cancellationToken);
        }

        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default)
        {
            WarmUpCallCount++;
            return WarmUpHandler(cancellationToken);
        }

        /// <inheritdoc />
        public Task<ApiResult<InferenceChatResponse>> ChatAsync(
            InferenceChatRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<InferenceChatResponse>.Success(
                new InferenceChatResponse("TestProvider", "test-model.gguf", "OK", 10, DateTimeOffset.UtcNow)));
    }
}
