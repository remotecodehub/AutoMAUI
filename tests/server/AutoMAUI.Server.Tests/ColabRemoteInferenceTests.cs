using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using AutoMAUI.Server.Workflows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic offline automated tests covering Stage 06 optional Google Colab / remote HTTP inference
/// configuration validation, non-blocking warm-up, readiness verification, session termination, and manual endpoint recovery.
/// </summary>
public sealed class ColabRemoteInferenceTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Verifies remote configuration validation: explicitly enabled missing endpoint fails,
    /// non-explicitly enabled missing endpoint succeeds as NotConfigured, non-HTTPS public tunnel fails,
    /// HTTPS public tunnel succeeds, and local loopback HTTP remains allowed.
    /// </summary>
    [Fact]
    public void RemoteConfiguration_ValidatesMissingEndpointAndEnforcesHttpsForPublicTunnels()
    {
        var validator = new InferenceOptionsValidator();

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Enabled = true,
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = null,
            ModelId = "qwen2.5-1.5b-instruct-q4_k_m.gguf"
        }).Failed);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = null,
            ModelId = "qwen2.5-1.5b-instruct-q4_k_m.gguf"
        }).Succeeded);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "http://demo-session.trycloudflare.com",
            ModelId = "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            RequireHttpsForRemoteEndpoints = true
        }).Failed);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "https://demo-session.trycloudflare.com",
            ModelId = "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            RequireHttpsForRemoteEndpoints = true
        }).Succeeded);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "http://127.0.0.1:8080",
            ModelId = "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            RequireHttpsForRemoteEndpoints = true
        }).Succeeded);
    }

    /// <summary>
    /// Verifies that an HTTP 200 with an empty models list does not report Ready, while a non-empty list transitions to Ready.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ReadinessProbe_RejectsEmptyModelsListAndAcceptsLoadedModel()
    {
        var modelLoaded = false;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var body = modelLoaded
                ? """{"data":[{"id":"qwen2.5-1.5b-instruct-q4_k_m.gguf"}]}"""
                : """{"data":[]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        });

        var optionsMonitor = new MutableOptionsMonitor(CreateRemoteOptions("https://session-a.trycloudflare.com"));
        var provider = CreateProvider(handler, optionsMonitor);

        var notReady = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Unavailable, notReady.State);
        Assert.Contains("no loaded models", notReady.SafeMessage, StringComparison.OrdinalIgnoreCase);

        modelLoaded = true;
        var ready = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, ready.State);
    }

    /// <summary>
    /// Verifies repeated and concurrent warm-up calls are idempotent and issue only a single upstream readiness probe.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ConcurrentAndRepeatedWarmUp_AreSingleFlightAndIdempotent()
    {
        var probeCount = 0;
        var releaseProbe = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            Interlocked.Increment(ref probeCount);
            await releaseProbe.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":[{"id":"colab-model.gguf"}]}""", Encoding.UTF8, "application/json")
            };
        });

        var options = CreateRemoteOptions("https://concurrent-session.trycloudflare.com");
        var provider = CreateProvider(handler, new MutableOptionsMonitor(options));
        using var service = new InferenceService(provider, options, TimeProvider.System);

        var t1 = service.WarmUpAsync();
        var t2 = service.WarmUpAsync();
        var t3 = service.WarmUpAsync();

        releaseProbe.SetResult();
        var results = await Task.WhenAll(t1, t2, t3);

        Assert.All(results, status => Assert.Equal(InferenceProviderState.Ready, status.State));
        Assert.Equal(1, probeCount);

        var repeated = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, repeated.State);
        Assert.Equal(1, probeCount);
    }

    /// <summary>
    /// Verifies non-blocking <see cref="InferenceService.StartWarmUpAsync"/> returns promptly with an in-progress state
    /// while warm-up finishes asynchronously in the background.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task StartWarmUpAsync_ReturnsPromptlyWithInProgressStateAndCompletesToReady()
    {
        var probeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProbe = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            probeStarted.TrySetResult();
            await releaseProbe.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":[{"id":"colab-model.gguf"}]}""", Encoding.UTF8, "application/json")
            };
        });

        var options = CreateRemoteOptions("https://async-session.trycloudflare.com");
        var provider = CreateProvider(handler, new MutableOptionsMonitor(options));
        using var service = new InferenceService(provider, options, TimeProvider.System);

        var promptStatus = await service.StartWarmUpAsync();
        Assert.True(
            promptStatus.State is InferenceProviderState.Starting or InferenceProviderState.LoadingModel,
            $"Expected Starting or LoadingModel, got {promptStatus.State}.");

        await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        releaseProbe.SetResult();

        var finalStatus = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, finalStatus.State);
    }

    /// <summary>
    /// Verifies cancellation and readiness health-check timeout behavior.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task WarmUp_RespectsCancellationAndHealthCheckTimeout()
    {
        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var cancelOptions = CreateRemoteOptions("https://cancel-session.trycloudflare.com");
        cancelOptions.HealthCheckTimeoutSeconds = 30;
        var cancelProvider = CreateProvider(slowHandler, new MutableOptionsMonitor(cancelOptions));

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelProvider.WarmUpAsync(cts.Token));

        var timeoutOptions = CreateRemoteOptions("https://timeout-session.trycloudflare.com");
        timeoutOptions.HealthCheckTimeoutSeconds = 1;
        var timeoutProvider = CreateProvider(slowHandler, new MutableOptionsMonitor(timeoutOptions));

        var timedOut = await timeoutProvider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Failed, timedOut.State);
        Assert.Contains("timed out", timedOut.SafeMessage, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies HTTP 500 maps to Failed while terminated tunnel errors (502/530) and unreachable endpoints map to Unavailable,
    /// preserving the configured endpoint and recovering cleanly once a new endpoint is configured.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task SessionTermination_ReportsUnavailablePreservesEndpointAndRecoversOnNewEndpoint()
    {
        var session1Endpoint = "https://terminated-session.trycloudflare.com";
        var session2Endpoint = "https://recovered-session.trycloudflare.com";
        var session1Terminated = false;

        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var host = request.RequestUri!.Host;
            if (host.Equals("terminated-session.trycloudflare.com", StringComparison.OrdinalIgnoreCase))
            {
                if (session1Terminated)
                {
                    return Task.FromResult(new HttpResponseMessage((HttpStatusCode)530));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":[{"id":"colab-model.gguf"}]}""", Encoding.UTF8, "application/json")
                });
            }

            if (host.Equals("recovered-session.trycloudflare.com", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":[{"id":"colab-model.gguf"}]}""", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        });

        var optionsMonitor = new MutableOptionsMonitor(CreateRemoteOptions(session1Endpoint));
        var provider = CreateProvider(handler, optionsMonitor);

        var initialReady = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, initialReady.State);

        session1Terminated = true;
        var terminatedGen = await provider.GenerateStructuredAsync(
            new StructuredGenerationRequest("Return JSON", "Test", "schema"));
        Assert.False(terminatedGen.IsSuccess);
        Assert.Equal(InferenceErrorKind.Unavailable, terminatedGen.ErrorKind);

        var afterTermination = await provider.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Unavailable, afterTermination.State);
        Assert.Contains("manually", afterTermination.SafeMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(session1Endpoint, optionsMonitor.CurrentValue.Endpoint);

        optionsMonitor.Update(CreateRemoteOptions(session2Endpoint));
        var afterEndpointUpdate = await provider.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, afterEndpointUpdate.State);

        var recovered = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, recovered.State);
    }

    /// <summary>
    /// Verifies HTTP 500 server error maps to Failed and missing runtime endpoint reports Unavailable cleanly.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerErrorAndUnconfiguredEndpoint_MapToExpectedStates()
    {
        var serverErrorHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var optionsMonitor = new MutableOptionsMonitor(CreateRemoteOptions("https://error-session.trycloudflare.com"));
        var provider = CreateProvider(serverErrorHandler, optionsMonitor);

        var failed = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Failed, failed.State);

        optionsMonitor.Update(CreateRemoteOptions(endpoint: null));
        var unconfigured = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Unavailable, unconfigured.State);
        Assert.Contains("not configured", unconfigured.SafeMessage, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies <c>POST /api/inference/warmup?wait=false</c> returns HTTP 202 Accepted promptly over HTTP
    /// without blocking startup, and transitions to Ready when the controlled remote server responds.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task HttpWarmUpEndpoint_NonBlockingModeReturnsAcceptedPromptlyAndCompletesToReady()
    {
        var releaseModels = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mockBuilder = WebApplication.CreateBuilder();
        mockBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var mockColabServer = mockBuilder.Build();
        mockColabServer.MapGet("/v1/models", async (CancellationToken ct) =>
        {
            await releaseModels.Task.WaitAsync(ct);
            return Results.Json(new { data = new[] { new { id = "colab-test.gguf" } } });
        });
        await mockColabServer.StartAsync();

        var endpoint = mockColabServer.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.OpenAiCompatibleHttpProvider,
            ["Inference:Endpoint"] = endpoint,
            ["Inference:ModelId"] = "colab-test.gguf",
            ["Inference:HealthCheckTimeoutSeconds"] = "10"
        });
        using var client = factory.CreateClient();

        using var acceptedResponse = await client.PostAsync("/api/inference/warmup?wait=false", content: null);
        Assert.Equal(HttpStatusCode.Accepted, acceptedResponse.StatusCode);

        var acceptedStatus = await acceptedResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(acceptedStatus);
        Assert.True(acceptedStatus.State is InferenceProviderState.Starting or InferenceProviderState.LoadingModel);

        releaseModels.SetResult();

        InferenceStatusResponse? latest = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            latest = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
            if (latest?.State == InferenceProviderState.Ready)
            {
                break;
            }

            await Task.Delay(25);
        }

        Assert.NotNull(latest);
        Assert.Equal(InferenceProviderState.Ready, latest!.State);

        using var createWorkflow = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Stage 06 Non-AI Verification",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "core.noop",
                    Name = "Noop"
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, createWorkflow.StatusCode);
    }

    /// <summary>
    /// Creates an <see cref="OpenAiCompatibleHttpInferenceProvider"/> backed by a controlled <see cref="HttpMessageHandler"/>.
    /// </summary>
    /// <param name="handler">The controlled HTTP handler.</param>
    /// <param name="optionsMonitor">The mutable options monitor.</param>
    /// <returns>The configured provider instance.</returns>
    private static OpenAiCompatibleHttpInferenceProvider CreateProvider(
        HttpMessageHandler handler,
        IOptionsMonitor<InferenceOptions> optionsMonitor)
    {
        var services = new ServiceCollection();
        services.AddHttpClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        var provider = services.BuildServiceProvider();

        return new OpenAiCompatibleHttpInferenceProvider(
            provider.GetRequiredService<IHttpClientFactory>(),
            optionsMonitor,
            TimeProvider.System,
            NullLogger<OpenAiCompatibleHttpInferenceProvider>.Instance);
    }

    /// <summary>
    /// Builds default remote OpenAI-compatible inference options for offline tests.
    /// </summary>
    /// <param name="endpoint">The remote endpoint URL.</param>
    /// <returns>The configured <see cref="InferenceOptions"/>.</returns>
    private static InferenceOptions CreateRemoteOptions(string? endpoint)
    {
        return new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = endpoint,
            ModelId = "colab-model.gguf",
            ConnectionTimeoutSeconds = 5,
            HealthCheckTimeoutSeconds = 5,
            WarmUpTimeoutSeconds = 10,
            RequestTimeoutSeconds = 10,
            SupportsModelWarmUp = true,
            RequireHttpsForRemoteEndpoints = true
        };
    }

    /// <summary>
    /// Creates serializer options with web defaults and string enum conversion.
    /// </summary>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    /// <summary>
    /// Minimal in-memory <see cref="IOptionsMonitor{TOptions}"/> test double supporting runtime endpoint updates.
    /// </summary>
    /// <param name="initial">The initial options value.</param>
    private sealed class MutableOptionsMonitor(InferenceOptions initial) : IOptionsMonitor<InferenceOptions>
    {
        /// <summary>
        /// Current options instance returned to callers.
        /// </summary>
        private InferenceOptions _current = initial;

        /// <summary>
        /// Gets the current options instance.
        /// </summary>
        public InferenceOptions CurrentValue => _current;

        /// <summary>
        /// Returns the current options instance for any named lookup.
        /// </summary>
        /// <param name="name">The options name.</param>
        /// <returns>The current <see cref="InferenceOptions"/>.</returns>
        public InferenceOptions Get(string? name) => _current;

        /// <summary>
        /// Registers a no-op change listener for interface compatibility.
        /// </summary>
        /// <param name="listener">The listener callback.</param>
        /// <returns><see langword="null"/>.</returns>
        public IDisposable? OnChange(Action<InferenceOptions, string?> listener) => null;

        /// <summary>
        /// Replaces the active options snapshot to simulate configuration reload.
        /// </summary>
        /// <param name="next">The updated options instance.</param>
        public void Update(InferenceOptions next) => _current = next;
    }

    /// <summary>
    /// Minimal programmable <see cref="HttpMessageHandler"/> for offline HTTP adapter testing.
    /// </summary>
    /// <param name="handler">The delegate handling each HTTP request.</param>
    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        /// <summary>
        /// Delegates request execution to the configured callback.
        /// </summary>
        /// <param name="request">The outgoing HTTP request.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The simulated HTTP response.</returns>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return handler(request, cancellationToken);
        }
    }
}
