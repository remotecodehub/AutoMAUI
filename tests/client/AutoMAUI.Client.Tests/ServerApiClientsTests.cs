using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using AutoMAUI.Client.Shared.Api.Clients;
using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;
using AutoMAUI.Client.Shared.Api.Serialization;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies request URI construction, JSON serialization, error normalization, timeouts,
/// and cancellation propagation across all typed AutoMAUI Server HTTP clients.
/// </summary>
public sealed class ServerApiClientsTests
{
    /// <summary>
    /// Default valid test server options.
    /// </summary>
    private static readonly ServerApiOptions ValidOptions = new()
    {
        BaseAddress = "https://api.automaui.test/",
        RequestTimeoutSeconds = 5,
        HealthCheckTimeoutSeconds = 2
    };

    /// <summary>
    /// Verifies that <see cref="ServerHealthApiClient"/> queries <c>/health/live</c> and <c>/health/ready</c>
    /// and deserializes the structured server health payload.
    /// </summary>
    [Fact]
    public async Task HealthClient_ParsesLiveAndReadyResponses()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var checkName = request.RequestUri!.AbsolutePath.EndsWith("live") ? "self" : "readiness";
            var json = $$"""
            {
              "service": "AutoMAUI.Server",
              "status": "Healthy",
              "totalDurationMs": 1.25,
              "checks": {
                "{{checkName}}": {
                  "status": "Healthy",
                  "description": "Process is running.",
                  "durationMs": 0.42
                }
              }
            }
            """;

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, json));
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new ServerHealthApiClient(httpClient, ValidOptions);

        var live = await client.GetLiveAsync();
        var ready = await client.GetReadyAsync();

        Assert.True(live.IsSuccess);
        Assert.Equal("AutoMAUI.Server", live.Value!.Service);
        Assert.Contains("self", live.Value.Checks.Keys);

        Assert.True(ready.IsSuccess);
        Assert.Contains("readiness", ready.Value!.Checks.Keys);

        Assert.Equal("https://api.automaui.test/health/live", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal("https://api.automaui.test/health/ready", handler.Requests[1].RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowsApiClient"/> constructs exact URIs and serializes camelCase + string enums.
    /// </summary>
    [Fact]
    public async Task WorkflowsClient_CreatesAndDeserializesWorkflowWithStringEnums()
    {
        string? capturedBody = null;
        var workflowId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();

        var handler = new StubHttpMessageHandler(async (request, ct) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(ct);
            var responseJson = $$"""
            {
              "id": "{{workflowId}}",
              "name": "Daily Report",
              "description": "Generates daily summary",
              "status": "Active",
              "currentRevisionNumber": 1,
              "createdAtUtc": "2026-12-19T10:00:00Z",
              "updatedAtUtc": "2026-12-19T10:00:00Z",
              "latestRevision": {
                "id": "{{revisionId}}",
                "workflowId": "{{workflowId}}",
                "revisionNumber": 1,
                "name": "Daily Report",
                "description": "Generates daily summary",
                "steps": [
                  {
                    "id": "step-1",
                    "activityType": "delay",
                    "name": "Wait",
                    "parameters": { "milliseconds": "100" }
                  }
                ],
                "createdAtUtc": "2026-12-19T10:00:00Z"
              }
            }
            """;

            return JsonResponse(HttpStatusCode.Created, responseJson);
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new WorkflowsApiClient(httpClient, ValidOptions);

        var result = await client.CreateAsync(new CreateWorkflowRequest
        {
            Name = "Daily Report",
            Description = "Generates daily summary",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "delay",
                    Name = "Wait",
                    Parameters = new Dictionary<string, string> { ["milliseconds"] = "100" }
                }
            ]
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(workflowId, result.Value!.Id);
        Assert.Equal(WorkflowStatus.Active, result.Value.Status);
        Assert.Single(result.Value.LatestRevision.Steps);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal("https://api.automaui.test/api/workflows", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.NotNull(capturedBody);
        Assert.Contains("\"activityType\":\"delay\"", capturedBody);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowExecutionsApiClient"/> targets all five established execution routes.
    /// </summary>
    [Fact]
    public async Task ExecutionsClient_ConstructsExactRoutesForAllOperations()
    {
        var workflowId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var executionId = Guid.NewGuid();

        var executionJson = $$"""
        {
          "id": "{{executionId}}",
          "workflowId": "{{workflowId}}",
          "workflowRevisionId": "{{revisionId}}",
          "revisionNumber": 2,
          "status": "Completed",
          "runtimeInstanceId": "elsa-123",
          "createdAtUtc": "2026-12-19T10:00:00Z",
          "startedAtUtc": "2026-12-19T10:00:01Z",
          "completedAtUtc": "2026-12-19T10:00:02Z",
          "failureMessage": null,
          "outputs": { "result": "ok" }
        }
        """;

        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var isList = request.Method == HttpMethod.Get &&
                         request.RequestUri!.AbsolutePath.EndsWith("/executions", StringComparison.Ordinal);

            return Task.FromResult(JsonResponse(
                request.Method == HttpMethod.Post && !request.RequestUri!.AbsolutePath.EndsWith("/cancel")
                    ? HttpStatusCode.Created
                    : HttpStatusCode.OK,
                isList ? $"[{executionJson}]" : executionJson));
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new WorkflowExecutionsApiClient(httpClient, ValidOptions);

        var startLatest = await client.StartLatestAsync(workflowId);
        var startRevision = await client.StartRevisionAsync(workflowId, revisionId);
        var list = await client.ListByWorkflowAsync(workflowId);
        var byId = await client.GetByIdAsync(executionId);
        var cancel = await client.CancelAsync(executionId);

        Assert.True(startLatest.IsSuccess);
        Assert.True(startRevision.IsSuccess);
        Assert.True(list.IsSuccess);
        Assert.True(byId.IsSuccess);
        Assert.True(cancel.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Completed, byId.Value!.Status);

        Assert.Equal($"https://api.automaui.test/api/workflows/{workflowId:D}/executions", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal($"https://api.automaui.test/api/workflows/{workflowId:D}/revisions/{revisionId:D}/executions", handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Equal($"https://api.automaui.test/api/workflows/{workflowId:D}/executions", handler.Requests[2].RequestUri!.AbsoluteUri);
        Assert.Equal($"https://api.automaui.test/api/executions/{executionId:D}", handler.Requests[3].RequestUri!.AbsoluteUri);
        Assert.Equal($"https://api.automaui.test/api/executions/{executionId:D}/cancel", handler.Requests[4].RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// Verifies that HTTP 400 ValidationProblemDetails preserves structured validation errors and trace ID.
    /// </summary>
    [Fact]
    public async Task WorkflowsClient_ParsesValidationProblemDetails()
    {
        const string problemJson = """
        {
          "title": "One or more workflow validation errors occurred.",
          "status": 400,
          "detail": "Workflow name is required.",
          "traceId": "trace-abc-123",
          "errors": {
            "name": ["Name must not be empty."]
          }
        }
        """;

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, problemJson, "application/problem+json")));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new WorkflowsApiClient(httpClient, ValidOptions);

        var result = await client.CreateAsync(new CreateWorkflowRequest());

        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.Validation, result.Error!.Kind);
        Assert.Equal(400, result.Error.StatusCode);
        Assert.Equal("trace-abc-123", result.Error.TraceId);
        Assert.NotNull(result.Error.ValidationErrors);
        Assert.Equal("Name must not be empty.", result.Error.ValidationErrors!["name"][0]);
    }

    /// <summary>
    /// Verifies HTTP 401, 403, 404, 409, 500, and 503 status code classification without leaking 500 details.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ApiErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, ApiErrorKind.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, ApiErrorKind.NotFound)]
    [InlineData(HttpStatusCode.Conflict, ApiErrorKind.Conflict)]
    [InlineData(HttpStatusCode.InternalServerError, ApiErrorKind.ServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ApiErrorKind.ServiceUnavailable)]
    public async Task WorkflowsClient_ClassifiesHttpErrorStatusCodesSafely(
        HttpStatusCode statusCode,
        ApiErrorKind expectedKind)
    {
        const string sensitiveDetail = "System.NullReferenceException at InternalSecret.cs:42";
        var json = JsonSerializer.Serialize(new
        {
            title = "Server error title",
            status = (int)statusCode,
            detail = sensitiveDetail,
            traceId = "trace-xyz"
        }, ServerApiJson.DefaultOptions);

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(statusCode, json, "application/problem+json")));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new WorkflowsApiClient(httpClient, ValidOptions);

        var result = await client.ListAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedKind, result.Error!.Kind);
        Assert.Equal((int)statusCode, result.Error.StatusCode);
        Assert.Equal("trace-xyz", result.Error.TraceId);

        if (statusCode == HttpStatusCode.InternalServerError)
        {
            Assert.DoesNotContain("NullReferenceException", result.Error.UserMessage);
        }
    }

    /// <summary>
    /// Verifies that malformed JSON payloads produce <see cref="ApiErrorKind.InvalidResponse"/>.
    /// </summary>
    [Fact]
    public async Task WorkflowsClient_MalformedJson_ReturnsInvalidResponseError()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, "{ not valid json")));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var client = new WorkflowsApiClient(httpClient, ValidOptions);

        var result = await client.ListAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.InvalidResponse, result.Error!.Kind);
    }

    /// <summary>
    /// Verifies that connection-refused and generic network exceptions are classified distinctly.
    /// </summary>
    [Fact]
    public async Task HealthClient_ClassifiesConnectionRefusedAndNetworkUnavailable()
    {
        var refusedHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException(
                "Connection refused",
                new SocketException((int)SocketError.ConnectionRefused)));

        using var refusedHttp = new HttpClient(refusedHandler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var refusedResult = await new ServerHealthApiClient(refusedHttp, ValidOptions).GetLiveAsync();

        Assert.False(refusedResult.IsSuccess);
        Assert.Equal(ApiErrorKind.ConnectionRefused, refusedResult.Error!.Kind);
        Assert.True(refusedResult.Error.IsTransient);

        var offlineHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("No such host is known."));

        using var offlineHttp = new HttpClient(offlineHandler) { BaseAddress = new Uri(ValidOptions.BaseAddress!) };
        var offlineResult = await new ServerHealthApiClient(offlineHttp, ValidOptions).GetLiveAsync();

        Assert.False(offlineResult.IsSuccess);
        Assert.Equal(ApiErrorKind.NetworkUnavailable, offlineResult.Error!.Kind);
        Assert.True(offlineResult.Error.IsTransient);
    }

    /// <summary>
    /// Verifies that request timeout produces <see cref="ApiErrorKind.Timeout"/>
    /// while caller cancellation produces <see cref="ApiErrorKind.Canceled"/>.
    /// </summary>
    [Fact]
    public async Task HealthClient_DistinguishesTimeoutFromCallerCancellation()
    {
        var shortTimeoutOptions = new ServerApiOptions
        {
            BaseAddress = "https://api.automaui.test/",
            HealthCheckTimeoutSeconds = 1
        };

        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return JsonResponse(HttpStatusCode.OK, "{}");
        });

        using var slowHttp = new HttpClient(slowHandler) { BaseAddress = new Uri(shortTimeoutOptions.BaseAddress) };
        var client = new ServerHealthApiClient(slowHttp, shortTimeoutOptions);

        var timeoutResult = await client.GetLiveAsync();
        Assert.False(timeoutResult.IsSuccess);
        Assert.Equal(ApiErrorKind.Timeout, timeoutResult.Error!.Kind);

        using var callerCts = new CancellationTokenSource();
        callerCts.Cancel();
        var canceledResult = await client.GetLiveAsync(callerCts.Token);
        Assert.False(canceledResult.IsSuccess);
        Assert.Equal(ApiErrorKind.Canceled, canceledResult.Error!.Kind);
    }

    /// <summary>
    /// Verifies that missing base address configuration returns <see cref="ApiErrorKind.ConfigurationInvalid"/>
    /// without attempting a network call.
    /// </summary>
    [Fact]
    public async Task HealthClient_UnconfiguredBaseAddress_FailsBeforeSending()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("No HTTP call should be issued when unconfigured."));

        using var httpClient = new HttpClient(handler);
        var client = new ServerHealthApiClient(httpClient, new ServerApiOptions { BaseAddress = null });

        var result = await client.GetLiveAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.ConfigurationInvalid, result.Error!.Kind);
        Assert.Empty(handler.Requests);
    }

    /// <summary>
    /// Creates an <see cref="HttpResponseMessage"/> carrying UTF-8 JSON content.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="json">The raw JSON body.</param>
    /// <param name="mediaType">The response media type.</param>
    /// <returns>The constructed <see cref="HttpResponseMessage"/>.</returns>
    private static HttpResponseMessage JsonResponse(
        HttpStatusCode statusCode,
        string json,
        string mediaType = "application/json") =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, mediaType)
        };
}
