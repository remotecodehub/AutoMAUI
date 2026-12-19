using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Workflows;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end HTTP integration tests for the workflow management REST API.
/// </summary>
public sealed class WorkflowHttpTests
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Verifies creating, retrieving, listing, updating into a new revision, and reading immutable revision history over HTTP.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task WorkflowLifecycle_CreateGetListUpdateAndRevisions_Succeeds()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var createRequest = new CreateWorkflowRequest
        {
            Name = "Daily Report",
            Description = "Generates a daily summary.",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "delay",
                    Name = "Initial wait",
                    Parameters = new Dictionary<string, string> { ["seconds"] = "3" }
                }
            ]
        };

        using var createResponse = await client.PostAsJsonAsync("/api/workflows", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.NotNull(createResponse.Headers.Location);

        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Daily Report", created.Name);
        Assert.Equal(WorkflowStatus.Draft, created.Status);
        Assert.Equal(1, created.CurrentRevisionNumber);
        Assert.Single(created.LatestRevision.Steps);

        var fetched = await client.GetFromJsonAsync<WorkflowDetailResponse>($"/api/workflows/{created.Id}", JsonOptions);
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(1, fetched.CurrentRevisionNumber);

        var list = await client.GetFromJsonAsync<WorkflowSummaryResponse[]>("/api/workflows", JsonOptions);
        Assert.NotNull(list);
        Assert.Single(list);
        Assert.Equal(created.Id, list[0].Id);

        var updateRequest = new UpdateWorkflowRequest
        {
            Name = "Daily Report v2",
            Description = "Updated with second step.",
            Status = WorkflowStatus.Active,
            ExpectedRevisionNumber = 1,
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "delay",
                    Name = "Initial wait",
                    Parameters = new Dictionary<string, string> { ["seconds"] = "3" }
                },
                new WorkflowStepDto
                {
                    Id = "step-2",
                    ActivityType = "http.request",
                    Name = "Send summary",
                    Parameters = new Dictionary<string, string> { ["method"] = "POST" }
                }
            ]
        };

        using var updateResponse = await client.PutAsJsonAsync($"/api/workflows/{created.Id}", updateRequest);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal("Daily Report v2", updated.Name);
        Assert.Equal(WorkflowStatus.Active, updated.Status);
        Assert.Equal(2, updated.CurrentRevisionNumber);
        Assert.Equal(2, updated.LatestRevision.Steps.Count);

        var revisions = await client.GetFromJsonAsync<WorkflowRevisionResponse[]>(
            $"/api/workflows/{created.Id}/revisions",
            JsonOptions);
        Assert.NotNull(revisions);
        Assert.Equal(2, revisions.Length);
        Assert.Equal(1, revisions[0].RevisionNumber);
        Assert.Equal("Daily Report", revisions[0].Name);
        Assert.Single(revisions[0].Steps);
        Assert.Equal(2, revisions[1].RevisionNumber);
        Assert.Equal("Daily Report v2", revisions[1].Name);
        Assert.Equal(2, revisions[1].Steps.Count);
    }

    /// <summary>
    /// Verifies that the validation endpoint reports valid and invalid workflow definitions without persisting them.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ValidateEndpoint_ReturnsStructuredOutcomeWithoutPersisting()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var validRequest = new ValidateWorkflowRequest
        {
            Name = "Valid Candidate",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "delay",
                    Name = "Wait"
                }
            ]
        };

        using var validResponse = await client.PostAsJsonAsync("/api/workflows/validate", validRequest);
        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);

        var validPayload = await validResponse.Content.ReadFromJsonAsync<ValidateWorkflowResponse>(JsonOptions);
        Assert.NotNull(validPayload);
        Assert.True(validPayload.IsValid);
        Assert.Empty(validPayload.Errors);

        var invalidRequest = new ValidateWorkflowRequest
        {
            Name = "",
            Steps = []
        };

        using var invalidResponse = await client.PostAsJsonAsync("/api/workflows/validate", invalidRequest);
        Assert.Equal(HttpStatusCode.OK, invalidResponse.StatusCode);

        var invalidPayload = await invalidResponse.Content.ReadFromJsonAsync<ValidateWorkflowResponse>(JsonOptions);
        Assert.NotNull(invalidPayload);
        Assert.False(invalidPayload.IsValid);
        Assert.Contains(invalidPayload.Errors, static error => error.Code == "workflow.name.required");
        Assert.Contains(invalidPayload.Errors, static error => error.Code == "workflow.steps.required");

        var list = await client.GetFromJsonAsync<WorkflowSummaryResponse[]>("/api/workflows", JsonOptions);
        Assert.NotNull(list);
        Assert.Empty(list);
    }

    /// <summary>
    /// Verifies invalid create requests return HTTP 400 Problem Details with trace identifier and validation errors.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task Create_WithInvalidPayload_ReturnsValidationProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "",
            Steps = []
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("steps", out _));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Verifies duplicate workflow names and stale expected revision numbers return HTTP 409 Problem Details.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DuplicateNameAndStaleRevision_ReturnConflictProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var step = new WorkflowStepDto { Id = "step-1", ActivityType = "delay", Name = "Wait" };
        using var firstResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Conflict Flow",
            Steps = [step]
        });
        var created = await firstResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);

        using var duplicateResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "CONFLICT FLOW",
            Steps = [step]
        });

        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
        Assert.Equal("application/problem+json", duplicateResponse.Content.Headers.ContentType?.MediaType);

        using var staleUpdateResponse = await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = "Conflict Flow",
            ExpectedRevisionNumber = 99,
            Steps = [step]
        });

        Assert.Equal(HttpStatusCode.Conflict, staleUpdateResponse.StatusCode);
        Assert.Equal("application/problem+json", staleUpdateResponse.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// Verifies missing workflow identifiers return HTTP 404 Problem Details across GET, PUT, and revisions endpoints.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task MissingWorkflowId_ReturnsNotFoundProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();
        var missingId = Guid.NewGuid();

        using var getResponse = await client.GetAsync($"/api/workflows/{missingId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
        Assert.Equal("application/problem+json", getResponse.Content.Headers.ContentType?.MediaType);

        using var revisionsResponse = await client.GetAsync($"/api/workflows/{missingId}/revisions");
        Assert.Equal(HttpStatusCode.NotFound, revisionsResponse.StatusCode);
        Assert.Equal("application/problem+json", revisionsResponse.Content.Headers.ContentType?.MediaType);

        using var updateResponse = await client.PutAsJsonAsync($"/api/workflows/{missingId}", new UpdateWorkflowRequest
        {
            Name = "Does Not Exist",
            Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = "delay", Name = "Wait" }]
        });
        Assert.Equal(HttpStatusCode.NotFound, updateResponse.StatusCode);
        Assert.Equal("application/problem+json", updateResponse.Content.Headers.ContentType?.MediaType);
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
