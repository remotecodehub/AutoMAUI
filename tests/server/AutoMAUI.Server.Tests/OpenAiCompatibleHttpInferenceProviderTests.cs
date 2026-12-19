using System.Net;
using System.Text;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies <see cref="OpenAiCompatibleHttpInferenceProvider"/> and <see cref="InferenceOptionsValidator"/> using controlled HTTP handlers.
/// </summary>
public sealed class OpenAiCompatibleHttpInferenceProviderTests
{
    /// <summary>
    /// Ensures options validation allows disabled inference without endpoint/model and rejects invalid enabled settings.
    /// </summary>
    [Fact]
    public void OptionsValidator_ValidatesDisabledAndEnabledConfigurations()
    {
        var validator = new InferenceOptionsValidator();

        Assert.True(validator.Validate(null, new InferenceOptions { Provider = "Disabled" }).Succeeded);
        Assert.True(validator.Validate(null, new InferenceOptions { Provider = "UnknownProvider" }).Failed);
        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "not-a-uri",
            ModelId = ""
        }).Failed);
        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "https://user:pass@localhost:8080",
            ModelId = "qwen.gguf"
        }).Failed);
        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "http://localhost:8080",
            ModelId = "qwen.gguf"
        }).Succeeded);
    }

    /// <summary>
    /// Ensures status stays Stopped without I/O, warm-up probes <c>/v1/models</c> to Ready, and generation extracts structured JSON.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task WarmUpAndGenerate_AgainstControlledHttpHandler_Succeeds()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            callCount++;
            if (request.RequestUri!.AbsolutePath == "/v1/models")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":[{"id":"local-gguf"}]}""", Encoding.UTF8, "application/json")
                });
            }

            if (request.RequestUri.AbsolutePath == "/v1/chat/completions")
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                Assert.Equal("test-secret-token", request.Headers.Authorization?.Parameter);

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"model":"local-gguf","choices":[{"message":{"role":"assistant","content":"{\"summary\":\"ok\"}"}}]}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var provider = CreateProvider(handler, apiKey: "test-secret-token");

        var initialStatus = await provider.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, initialStatus.State);
        Assert.Equal(0, callCount);

        var warmedStatus = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, warmedStatus.State);
        Assert.Equal(1, callCount);

        var genResult = await provider.GenerateStructuredAsync(new StructuredGenerationRequest(
            "Return JSON",
            "Summarize",
            "summary_schema"));

        Assert.True(genResult.IsSuccess);
        Assert.Equal("""{"summary":"ok"}""", genResult.RawJson);
        Assert.Equal("local-gguf", genResult.ModelId);
    }

    /// <summary>
    /// Ensures connection failures, HTTP errors, malformed payloads, and oversized responses map to safe failure states.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task Failures_MapToSafeErrorKindsAndStates()
    {
        var unreachableProvider = CreateProvider(new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Connection refused")));

        var warmUpUnreachable = await unreachableProvider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Unavailable, warmUpUnreachable.State);

        var genUnreachable = await unreachableProvider.GenerateStructuredAsync(
            new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.Unavailable, genUnreachable.ErrorKind);

        var httpErrorProvider = CreateProvider(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("Sensitive upstream stack trace", Encoding.UTF8, "text/plain")
            })));

        var warmUpError = await httpErrorProvider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Failed, warmUpError.State);

        var genError = await httpErrorProvider.GenerateStructuredAsync(
            new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.ProviderFailure, genError.ErrorKind);
        Assert.DoesNotContain("Sensitive upstream stack trace", genError.SafeErrorMessage!, StringComparison.Ordinal);

        var malformedProvider = CreateProvider(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"unexpected":true}""", Encoding.UTF8, "application/json")
            })));

        var genMalformed = await malformedProvider.GenerateStructuredAsync(
            new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.InvalidResponse, genMalformed.ErrorKind);

        var oversizedProvider = CreateProvider(
            new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new string('x', 500), Encoding.UTF8, "application/json")
            })),
            maxResponseBytes: 128);

        var genOversized = await oversizedProvider.GenerateStructuredAsync(
            new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.ResponseTooLarge, genOversized.ErrorKind);
    }

    /// <summary>
    /// Creates an <see cref="OpenAiCompatibleHttpInferenceProvider"/> backed by the supplied stub HTTP handler.
    /// </summary>
    /// <param name="handler">The stub HTTP message handler.</param>
    /// <param name="apiKey">An optional API key.</param>
    /// <param name="maxResponseBytes">The maximum response size in bytes.</param>
    /// <returns>A configured provider instance.</returns>
    private static OpenAiCompatibleHttpInferenceProvider CreateProvider(
        HttpMessageHandler handler,
        string? apiKey = null,
        int maxResponseBytes = 4096)
    {
        var services = new ServiceCollection();
        services.AddHttpClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        var sp = services.BuildServiceProvider();
        var options = Options.Create(new InferenceOptions
        {
            Provider = InferenceOptions.OpenAiCompatibleHttpProvider,
            Endpoint = "http://127.0.0.1:8080",
            ModelId = "local-gguf",
            ApiKey = apiKey,
            MaxResponseBytes = maxResponseBytes
        });

        return new OpenAiCompatibleHttpInferenceProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            options,
            TimeProvider.System,
            NullLogger<OpenAiCompatibleHttpInferenceProvider>.Instance);
    }
}
