using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end HTTP integration tests for workflow execution REST endpoints and persisted execution state.
/// </summary>
public sealed class WorkflowExecutionHttpTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Verifies starting an execution of the latest revision, starting a specific historical revision, listing, inspecting, and rejecting cancellation of a completed execution.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ExecutionEndpoints_StartLatestStartRevisionInspectListAndCancelTerminal_Succeed()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var createResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Executable Flow",
            Description = "Revision 1",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "core.noop",
                    Name = "Initial no-op"
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);
        var revision1Id = created.LatestRevision.Id;

        using var activateResponse = await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = "Executable Flow",
            Description = "Revision 2 active",
            Status = WorkflowStatus.Active,
            ExpectedRevisionNumber = 1,
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "core.log",
                    Name = "Emit diagnostic",
                    Parameters = new Dictionary<string, string> { ["message"] = "Hello from rev 2" }
                }
            ]
        });
        Assert.Equal(HttpStatusCode.OK, activateResponse.StatusCode);

        using var startLatestResponse = await client.PostAsync($"/api/workflows/{created.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.Created, startLatestResponse.StatusCode);
        Assert.NotNull(startLatestResponse.Headers.Location);

        var latestExecution = await startLatestResponse.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(JsonOptions);
        Assert.NotNull(latestExecution);
        Assert.Equal(WorkflowExecutionStatus.Completed, latestExecution.Status);
        Assert.Equal(2, latestExecution.RevisionNumber);
        Assert.False(string.IsNullOrWhiteSpace(latestExecution.RuntimeInstanceId));

        using var startRev1Response = await client.PostAsync(
            $"/api/workflows/{created.Id}/revisions/{revision1Id}/executions",
            content: null);
        Assert.Equal(HttpStatusCode.Created, startRev1Response.StatusCode);

        var rev1Execution = await startRev1Response.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(JsonOptions);
        Assert.NotNull(rev1Execution);
        Assert.Equal(revision1Id, rev1Execution.WorkflowRevisionId);
        Assert.Equal(1, rev1Execution.RevisionNumber);
        Assert.Equal(WorkflowExecutionStatus.Completed, rev1Execution.Status);

        var fetched = await client.GetFromJsonAsync<WorkflowExecutionResponse>(
            $"/api/executions/{latestExecution.Id}",
            JsonOptions);
        Assert.NotNull(fetched);
        Assert.Equal(latestExecution.Id, fetched.Id);
        Assert.Equal(WorkflowExecutionStatus.Completed, fetched.Status);

        var list = await client.GetFromJsonAsync<WorkflowExecutionResponse[]>(
            $"/api/workflows/{created.Id}/executions",
            JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(2, list.Length);

        using var cancelResponse = await client.PostAsync($"/api/executions/{latestExecution.Id}/cancel", content: null);
        Assert.Equal(HttpStatusCode.Conflict, cancelResponse.StatusCode);
        Assert.Equal("application/problem+json", cancelResponse.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// Verifies inactive workflows return 409 Conflict and unsupported/unimplemented activities return 400 ValidationProblemDetails.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ExecutionEndpoints_DraftAndUnsupportedWorkflows_ReturnProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var draftCreate = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Inactive Flow",
            Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = "core.noop", Name = "No-op" }]
        });
        var draft = await draftCreate.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(draft);

        using var draftExecResponse = await client.PostAsync($"/api/workflows/{draft.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.Conflict, draftExecResponse.StatusCode);
        Assert.Equal("application/problem+json", draftExecResponse.Content.Headers.ContentType?.MediaType);

        using var unsupportedUpdate = await client.PutAsJsonAsync($"/api/workflows/{draft.Id}", new UpdateWorkflowRequest
        {
            Name = "Inactive Flow",
            Status = WorkflowStatus.Active,
            Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = "workflow.subflow", Name = "Planned subflow" }]
        });
        Assert.Equal(HttpStatusCode.OK, unsupportedUpdate.StatusCode);

        using var unsupportedExecResponse = await client.PostAsync($"/api/workflows/{draft.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, unsupportedExecResponse.StatusCode);
        Assert.Equal("application/problem+json", unsupportedExecResponse.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await unsupportedExecResponse.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Verifies missing workflow and execution identifiers return HTTP 404 Problem Details.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ExecutionEndpoints_MissingIdentifiers_ReturnNotFoundProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();
        var missingId = Guid.NewGuid();

        using var startResponse = await client.PostAsync($"/api/workflows/{missingId}/executions", content: null);
        Assert.Equal(HttpStatusCode.NotFound, startResponse.StatusCode);

        using var listResponse = await client.GetAsync($"/api/workflows/{missingId}/executions");
        Assert.Equal(HttpStatusCode.NotFound, listResponse.StatusCode);

        using var getResponse = await client.GetAsync($"/api/executions/{missingId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

        using var cancelResponse = await client.PostAsync($"/api/executions/{missingId}/cancel", content: null);
        Assert.Equal(HttpStatusCode.NotFound, cancelResponse.StatusCode);
    }

    /// <summary>
    /// Verifies an unexpected runtime failure returns HTTP 503 Problem Details while persisting the Failed execution record.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ExecutionEndpoints_RuntimeCrash_ReturnsServiceUnavailableAndPersistsFailedRecord()
    {
        var failingRuntime = new FakeWorkflowExecutionRuntime
        {
            Handler = static (_, _, _) => throw new InvalidOperationException("Simulated runtime outage")
        };

        await using var baseFactory = new TestServerFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IWorkflowExecutionRuntime>();
                services.AddSingleton<IWorkflowExecutionRuntime>(failingRuntime);
            });
        });

        using var client = factory.CreateClient();

        using var createResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Runtime Failure Flow",
            Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = "core.noop", Name = "No-op" }]
        });
        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);

        await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = "Runtime Failure Flow",
            Status = WorkflowStatus.Active,
            Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = "core.noop", Name = "No-op" }]
        });

        using var execResponse = await client.PostAsync($"/api/workflows/{created.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, execResponse.StatusCode);
        Assert.Equal("application/problem+json", execResponse.Content.Headers.ContentType?.MediaType);

        var executions = await client.GetFromJsonAsync<WorkflowExecutionResponse[]>(
            $"/api/workflows/{created.Id}/executions",
            JsonOptions);
        Assert.NotNull(executions);
        Assert.Single(executions);
        Assert.Equal(WorkflowExecutionStatus.Failed, executions[0].Status);
        Assert.False(string.IsNullOrWhiteSpace(executions[0].FailureMessage));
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
