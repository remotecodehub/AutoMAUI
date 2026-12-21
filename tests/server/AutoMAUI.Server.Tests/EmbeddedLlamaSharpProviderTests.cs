using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using AutoMAUI.Server.Workflows;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Standard automated tests for <see cref="EmbeddedLlamaSharpInferenceProvider"/> that require no GGUF model file or GPU.
/// </summary>
public sealed class EmbeddedLlamaSharpProviderTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Ensures <see cref="InferenceOptionsValidator"/> enforces required embedded GGUF settings and numeric bounds.
    /// </summary>
    [Fact]
    public void OptionsValidator_ValidatesEmbeddedLlamaSharpConfiguration()
    {
        var validator = new InferenceOptionsValidator();

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
            Enabled = true,
            Embedded = new EmbeddedGgufOptions { ModelPath = "" }
        }).Failed);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
            Enabled = true,
            Embedded = new EmbeddedGgufOptions { ModelPath = "model.gguf", ContextSize = 64 }
        }).Failed);

        Assert.True(validator.Validate(null, new InferenceOptions
        {
            Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
            Enabled = true,
            Embedded = new EmbeddedGgufOptions { ModelPath = "model.gguf", ContextSize = 2048, MaxTokens = 256 }
        }).Succeeded);
    }

    /// <summary>
    /// Ensures a missing model file keeps status Stopped lazily, reports Unavailable on warm-up, and rejects generation cleanly.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task MissingModelFile_ReportsStoppedLazilyAndUnavailableOnWarmUp()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing-model-{Guid.NewGuid():N}.gguf");
        await using var provider = new EmbeddedLlamaSharpInferenceProvider(
            Options.Create(new InferenceOptions
            {
                Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
                Embedded = new EmbeddedGgufOptions { ModelPath = missingPath }
            }),
            TimeProvider.System,
            NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);

        var before = await provider.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, before.State);

        var afterWarmUp = await provider.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Unavailable, afterWarmUp.State);
        Assert.DoesNotContain(missingPath, afterWarmUp.SafeMessage!, StringComparison.Ordinal);

        var generation = await provider.GenerateStructuredAsync(
            new StructuredGenerationRequest("System", "User", "schema"));
        Assert.False(generation.IsSuccess);
        Assert.Equal(InferenceErrorKind.Unavailable, generation.ErrorKind);
    }

    /// <summary>
    /// Ensures an invalid non-GGUF file fails safely during warm-up without crashing the host.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CorruptModelFile_WarmUpReportsFailedSafely()
    {
        var corruptPath = Path.Combine(Path.GetTempPath(), $"corrupt-model-{Guid.NewGuid():N}.gguf");
        await File.WriteAllTextAsync(corruptPath, "not-a-valid-gguf-binary");

        try
        {
            await using var provider = new EmbeddedLlamaSharpInferenceProvider(
                Options.Create(new InferenceOptions
                {
                    Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
                    Embedded = new EmbeddedGgufOptions { ModelPath = corruptPath }
                }),
                TimeProvider.System,
                NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);

            var status = await provider.WarmUpAsync();
            Assert.True(status.State is InferenceProviderState.Failed or InferenceProviderState.Unavailable);
        }
        finally
        {
            if (File.Exists(corruptPath))
            {
                File.Delete(corruptPath);
            }
        }
    }

    /// <summary>
    /// Ensures disposal transitions the provider to Stopped and rejects subsequent generation attempts safely.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DisposeAsync_TransitionsToStoppedAndRejectsSubsequentCalls()
    {
        var provider = new EmbeddedLlamaSharpInferenceProvider(
            Options.Create(new InferenceOptions
            {
                Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
                Embedded = new EmbeddedGgufOptions { ModelPath = "nonexistent.gguf" }
            }),
            TimeProvider.System,
            NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);

        await provider.DisposeAsync();

        var status = await provider.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, status.State);

        var generation = await provider.GenerateStructuredAsync(
            new StructuredGenerationRequest("System", "User", "schema"));
        Assert.False(generation.IsSuccess);
        Assert.Equal(InferenceErrorKind.Unavailable, generation.ErrorKind);
    }

    /// <summary>
    /// Ensures the server starts cleanly with EmbeddedLlamaSharp configured for a missing file and non-AI workflows continue operating.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerWithEmbeddedMissingModel_StartsLazilyAndExecutesNonAiWorkflows()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"absent-{Guid.NewGuid():N}.gguf");

        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.EmbeddedLlamaSharpProvider,
            ["Inference:Embedded:ModelPath"] = missingPath
        });
        using var client = factory.CreateClient();

        var initialStatus = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(initialStatus);
        Assert.Equal(InferenceOptions.EmbeddedLlamaSharpProvider, initialStatus.ProviderName);
        Assert.Equal(InferenceProviderState.Stopped, initialStatus.State);

        using var warmUpResponse = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUpResponse.StatusCode);
        var warmed = await warmUpResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(warmed);
        Assert.Equal(InferenceProviderState.Unavailable, warmed.State);

        using var createResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Embedded Missing Model Non-AI Flow",
            Steps = [new WorkflowStepDto { Id = "s1", ActivityType = "core.noop", Name = "No-op" }]
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);

        await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = created.Name,
            Status = WorkflowStatus.Active,
            Steps = created.LatestRevision.Steps
        });

        using var execResponse = await client.PostAsync($"/api/workflows/{created.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.Created, execResponse.StatusCode);
        var execution = await execResponse.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(JsonOptions);
        Assert.NotNull(execution);
        Assert.Equal(WorkflowExecutionStatus.Completed, execution.Status);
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
