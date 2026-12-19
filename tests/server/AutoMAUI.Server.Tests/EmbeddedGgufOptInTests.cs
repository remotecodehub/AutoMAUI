using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Opt-in integration test suite validating real in-process GGUF inference through <see cref="EmbeddedLlamaSharpInferenceProvider"/>.
/// Skipped by default unless <c>AUTOMAI_GGUF_TESTS_ENABLED=true</c> and a valid <c>AUTOMAI_GGUF_MODEL_PATH</c> are provided.
/// </summary>
public sealed class EmbeddedGgufOptInTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Validates real GGUF model initialization, Ready lifecycle transition, idempotent warm-up, structured JSON generation, repeated requests, and clean unload/disposal.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact]
    public async Task EmbeddedGguf_LifecycleStructuredGenerationRepeatedCallsAndUnload_Succeed()
    {
        var options = BuildOptionsFromEnvironment(maxTokens: 64);

        await using var provider = new EmbeddedLlamaSharpInferenceProvider(
            Options.Create(options),
            TimeProvider.System,
            NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);
        using var service = new InferenceService(provider, options, TimeProvider.System);

        var before = await service.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, before.State);

        var warmed = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, warmed.State);

        var idempotent = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, idempotent.State);

        var request = new StructuredGenerationRequest(
            "You are a JSON generator. Return a compact JSON object with a 'status' string field.",
            "Return {\"status\":\"ok\"}.",
            "smoke_schema",
            RequiredJsonProperties: ["status"]);

        var first = await service.GenerateStructuredAsync(request);
        Assert.True(first.IsSuccess, first.SafeErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(first.RawJson));

        using (var doc = JsonDocument.Parse(first.RawJson!))
        {
            Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
            Assert.True(doc.RootElement.TryGetProperty("status", out _));
        }

        var second = await service.GenerateStructuredAsync(request);
        Assert.True(second.IsSuccess, second.SafeErrorMessage);
        Assert.False(string.IsNullOrWhiteSpace(second.RawJson));

        var unloaded = await provider.UnloadAsync();
        Assert.Equal(InferenceProviderState.Stopped, unloaded.State);
    }

    /// <summary>
    /// Validates maximum token enforcement and cancellation handling against a real loaded GGUF model.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact]
    public async Task EmbeddedGguf_MaxTokensAndCancellation_AreEnforced()
    {
        var options = BuildOptionsFromEnvironment(maxTokens: 16);

        await using var provider = new EmbeddedLlamaSharpInferenceProvider(
            Options.Create(options),
            TimeProvider.System,
            NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);
        using var service = new InferenceService(provider, options, TimeProvider.System);

        var warmed = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, warmed.State);

        var bounded = await provider.GenerateStructuredAsync(new StructuredGenerationRequest(
            "Output a JSON object.",
            "Write a JSON object with a short 'note' field.",
            "bounded_schema"));
        Assert.True(bounded.IsSuccess, bounded.SafeErrorMessage);
        Assert.True(bounded.RawJson!.Length <= 256);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var canceled = await service.GenerateStructuredAsync(
            new StructuredGenerationRequest("Output JSON.", "Generate JSON.", "cancel_schema"),
            cts.Token);
        Assert.False(canceled.IsSuccess);
        Assert.Equal(InferenceErrorKind.Canceled, canceled.ErrorKind);
    }

    /// <summary>
    /// Validates HTTP status and warm-up endpoints with a real embedded GGUF model.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact]
    public async Task EmbeddedGguf_HttpStatusAndWarmUpEndpoints_TransitionToReady()
    {
        var options = BuildOptionsFromEnvironment(maxTokens: 64);

        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.EmbeddedLlamaSharpProvider,
            ["Inference:Embedded:ModelPath"] = options.Embedded.ModelPath,
            ["Inference:Embedded:ContextSize"] = options.Embedded.ContextSize.ToString(),
            ["Inference:Embedded:GpuLayerCount"] = options.Embedded.GpuLayerCount.ToString(),
            ["Inference:Embedded:MaxTokens"] = options.Embedded.MaxTokens.ToString()
        });
        using var client = factory.CreateClient();

        var initial = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(initial);
        Assert.Equal(InferenceProviderState.Stopped, initial.State);

        using var warmUpResponse = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUpResponse.StatusCode);

        var ready = await warmUpResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(ready);
        Assert.Equal(InferenceProviderState.Ready, ready.State);
    }

    /// <summary>
    /// Builds <see cref="InferenceOptions"/> from the opt-in environment variables.
    /// </summary>
    /// <param name="maxTokens">The maximum tokens to generate.</param>
    /// <returns>Configured <see cref="InferenceOptions"/>.</returns>
    private static InferenceOptions BuildOptionsFromEnvironment(int maxTokens)
    {
        var modelPath = Environment.GetEnvironmentVariable(OptInGgufFactAttribute.ModelPathEnvVar)!;
        var contextSize = uint.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.ContextSizeEnvVar),
            out var parsedContext)
            ? parsedContext
            : 2048u;
        var gpuLayerCount = int.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.GpuLayerCountEnvVar),
            out var parsedGpuLayers)
            ? parsedGpuLayers
            : 0;

        return new InferenceOptions
        {
            Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
            RequestTimeoutSeconds = 120,
            WarmUpTimeoutSeconds = 120,
            Embedded = new EmbeddedGgufOptions
            {
                ModelPath = modelPath,
                ContextSize = contextSize,
                GpuLayerCount = gpuLayerCount,
                MaxTokens = maxTokens,
                Temperature = 0.0f,
                UseJsonGrammar = true
            }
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
}
