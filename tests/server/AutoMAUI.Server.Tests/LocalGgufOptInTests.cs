using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Explicitly opt-in integration tests targeting a locally running OpenAI-compatible <c>llama.cpp</c> GGUF server.
/// Never executed during ordinary builds or CI runs and never downloads models.
/// </summary>
public sealed class LocalGgufOptInTests
{
    /// <summary>
    /// Probes a locally configured <c>llama.cpp</c> server and requests a small structured JSON response when explicitly enabled.
    /// </summary>
    /// <returns>A task representing the asynchronous opt-in test execution.</returns>
    [Fact(Skip = "Opt-in test: requires a locally running OpenAI-compatible llama.cpp server configured via AUTOMAU_LOCAL_GGUF_ENDPOINT and AUTOMAU_LOCAL_GGUF_MODEL.")]
    public async Task LocalLlamaCppServer_WarmUpAndStructuredGeneration_Succeeds()
    {
        var endpoint = Environment.GetEnvironmentVariable("AUTOMAU_LOCAL_GGUF_ENDPOINT");
        var modelId = Environment.GetEnvironmentVariable("AUTOMAU_LOCAL_GGUF_MODEL");
        Assert.False(string.IsNullOrWhiteSpace(endpoint));
        Assert.False(string.IsNullOrWhiteSpace(modelId));

        var services = new ServiceCollection();
        services.AddHttpClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName);
        await using var sp = services.BuildServiceProvider();

        var options = new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = endpoint,
            ModelId = modelId
        };

        var provider = new OpenAiCompatibleHttpInferenceProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<OpenAiCompatibleHttpInferenceProvider>.Instance);

        using var service = new InferenceService(provider, options, TimeProvider.System);

        var status = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, status.State);

        var result = await service.GenerateStructuredAsync(new StructuredGenerationRequest(
            "Respond strictly with a JSON object containing a 'status' property.",
            "Return status ok.",
            "health_check",
            RequiredJsonProperties: ["status"]));

        Assert.True(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.RawJson));
    }
}
