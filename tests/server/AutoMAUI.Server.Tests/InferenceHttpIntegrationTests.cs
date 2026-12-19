using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Workflows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end HTTP integration tests verifying optional inference endpoints, startup independence, and non-AI workflow operation.
/// </summary>
public sealed class InferenceHttpIntegrationTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Verifies server startup with inference disabled, Unavailable status/warm-up reporting, and uninterrupted non-AI workflow execution.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerWithInferenceDisabled_StartsCleanlyAndExecutesNonAiWorkflows()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(status);
        Assert.Equal("Disabled", status.ProviderName);
        Assert.Equal(InferenceProviderState.Unavailable, status.State);
        Assert.False(status.SupportsWarmUp);

        using var warmUpResponse = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUpResponse.StatusCode);
        var warmed = await warmUpResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(warmed);
        Assert.Equal(InferenceProviderState.Unavailable, warmed.State);

        await VerifyNonAiWorkflowExecutionAsync(client, "Disabled Inference Non-AI Flow");
    }

    /// <summary>
    /// Verifies that when OpenAiCompatibleHttp is selected without an Endpoint and without explicit Enabled=true,
    /// the server starts cleanly, treats inference as NotConfigured in health/status, and keeps liveness independent.
    /// </summary>
    [Fact]
    public async Task ServerWithOpenAiProviderAndMissingEndpoint_StartsCleanlyAndReportsNotConfigured()
    {
        await using var factory = new TestServerFactory("Development", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.OpenAiCompatibleHttpProvider,
            ["Inference:Endpoint"] = null,
            ["Inference:ModelId"] = "qwen2.5-1.5b-instruct-q4_k_m.gguf"
        });
        using var client = factory.CreateClient();

        using var liveResponse = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

        using var readyResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, readyResponse.StatusCode);
        using var readyDoc = JsonDocument.Parse(await readyResponse.Content.ReadAsStringAsync());
        var inferenceCheck = readyDoc.RootElement.GetProperty("checks").GetProperty("inference_provider");
        Assert.Equal("Healthy", inferenceCheck.GetProperty("status").GetString());
        Assert.Equal("unconfigured", inferenceCheck.GetProperty("state").GetString());
        Assert.Equal("NotConfigured", inferenceCheck.GetProperty("data").GetProperty("configurationStatus").GetString());

        var status = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(status);
        Assert.Equal(InferenceProviderState.Unavailable, status.State);
        Assert.Contains("NotConfigured", status.Message, StringComparison.OrdinalIgnoreCase);

        await VerifyNonAiWorkflowExecutionAsync(client, "NotConfigured Endpoint Non-AI Flow");
    }

    /// <summary>
    /// Verifies server startup with an unreachable inference endpoint succeeds lazily without blocking non-AI workflows.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerWithUnavailableInferenceEndpoint_StartsLazilyAndReportsUnavailableOnWarmUp()
    {
        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.OpenAiCompatibleHttpProvider,
            ["Inference:Endpoint"] = "http://127.0.0.1:1",
            ["Inference:ModelId"] = "unavailable-model.gguf",
            ["Inference:WarmUpTimeoutSeconds"] = "5"
        });
        using var client = factory.CreateClient();

        var initialStatus = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(initialStatus);
        Assert.Equal(InferenceProviderState.Stopped, initialStatus.State);

        using var warmUpResponse = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUpResponse.StatusCode);

        var afterWarmUp = await warmUpResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(afterWarmUp);
        Assert.Equal(InferenceProviderState.Unavailable, afterWarmUp.State);

        await VerifyNonAiWorkflowExecutionAsync(client, "Unavailable Endpoint Non-AI Flow");
    }

    /// <summary>
    /// Verifies status does not trigger model loading while warm-up probes a controlled local OpenAI-compatible server to Ready.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerWithControlledLocalOpenAiEndpoint_StatusIsLazyAndWarmUpTransitionsToReady()
    {
        var modelsProbeCount = 0;
        var mockBuilder = WebApplication.CreateBuilder();
        mockBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var mockLlmServer = mockBuilder.Build();
        mockLlmServer.MapGet("/v1/models", () =>
        {
            Interlocked.Increment(ref modelsProbeCount);
            return Results.Json(new { data = new[] { new { id = "local-test.gguf" } } });
        });
        await mockLlmServer.StartAsync();

        var mockEndpoint = mockLlmServer.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.OpenAiCompatibleHttpProvider,
            ["Inference:Endpoint"] = mockEndpoint,
            ["Inference:ModelId"] = "local-test.gguf"
        });
        using var client = factory.CreateClient();

        var statusBefore = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(statusBefore);
        Assert.Equal(InferenceProviderState.Stopped, statusBefore.State);
        Assert.Equal(0, modelsProbeCount);

        using var warmUp1 = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUp1.StatusCode);
        var warmed1 = await warmUp1.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(warmed1);
        Assert.Equal(InferenceProviderState.Ready, warmed1.State);
        Assert.Equal(1, modelsProbeCount);

        using var warmUp2 = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUp2.StatusCode);
        Assert.Equal(1, modelsProbeCount);
    }

    /// <summary>
    /// Creates, activates, and executes a non-AI workflow over HTTP to confirm inference independence.
    /// </summary>
    /// <param name="client">The test HTTP client.</param>
    /// <param name="workflowName">The unique workflow name.</param>
    /// <returns>A task representing the asynchronous verification.</returns>
    private static async Task VerifyNonAiWorkflowExecutionAsync(HttpClient client, string workflowName)
    {
        using var createResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = workflowName,
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "data.transform",
                    Name = "Uppercase",
                    Parameters = new Dictionary<string, string>
                    {
                        ["operation"] = "uppercase",
                        ["input"] = "ready",
                        ["outputKey"] = "result"
                    }
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);

        using var activateResponse = await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = workflowName,
            Status = WorkflowStatus.Active,
            Steps = created.LatestRevision.Steps
        });
        Assert.Equal(HttpStatusCode.OK, activateResponse.StatusCode);

        using var execResponse = await client.PostAsync($"/api/workflows/{created.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.Created, execResponse.StatusCode);
        var execution = await execResponse.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(JsonOptions);
        Assert.NotNull(execution);
        Assert.Equal(WorkflowExecutionStatus.Completed, execution.Status);
        Assert.Equal("READY", execution.Outputs["result"]);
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
