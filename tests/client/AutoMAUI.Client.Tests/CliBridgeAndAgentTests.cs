using System.Net;
using AutoMAUI.Client.Cli;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies <c>AutoMAUI.Client.Cli</c> argument parsing, security restrictions, loopback HTTP bridge mode,
/// and interactive/non-interactive console workflow agent commands using offline fakes.
/// </summary>
public sealed class CliBridgeAndAgentTests
{
    /// <summary>Verifies <c>--help</c> parses cleanly and produces documented usage text.</summary>
    [Fact]
    public void CliArguments_HelpSwitch_SucceedsAndReturnsUsage()
    {
        var parsed = CliArguments.Parse(["--help"]);

        Assert.True(parsed.IsValid);
        Assert.True(parsed.ShowHelp);
        Assert.Contains("--bridge", CliArguments.GetHelpText());
    }

    /// <summary>Verifies secret-bearing CLI switches and <c>0.0.0.0</c> server endpoints are rejected.</summary>
    [Theory]
    [InlineData("--api-key", "secret123")]
    [InlineData("--token", "hf_abc")]
    [InlineData("--bridge", "http://0.0.0.0:5055/")]
    public void CliArguments_RejectsSecretsAndInvalidServerEndpoints(string flag, string value)
    {
        var parsed = CliArguments.Parse([flag, value]);

        Assert.False(parsed.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(parsed.ErrorMessage));
    }

    /// <summary>
    /// Verifies that <see cref="CliBrowserBridgeServer"/> binds only to loopback, rejects untrusted origins
    /// and missing tokens, and serves allowlisted workflow endpoints when paired.
    /// </summary>
    [Fact]
    public async Task CliBrowserBridgeServer_EnforcesLoopbackOriginAndSessionPairing()
    {
        var args = CliArguments.Parse(["--bridge", "http://192.168.3.2:5055/", "--port", "0"]);
        Assert.True(args.IsValid);

        await using var bridge = CliBrowserBridgeServer.Create(args, services =>
        {
            services.AddSingleton<IWorkflowsApiClient>(new StubCliWorkflowsClient());
        });

        await bridge.StartAsync();
        Assert.StartsWith("http://127.0.0.1:", bridge.BoundUrl, StringComparison.Ordinal);

        using var http = new HttpClient();

        // Missing token -> 401
        using var noTokenResp = await http.GetAsync($"{bridge.BoundUrl}/bridge/status");
        Assert.Equal(HttpStatusCode.Unauthorized, noTokenResp.StatusCode);

        // Untrusted origin -> 403
        using var badOriginReq = new HttpRequestMessage(HttpMethod.Get, $"{bridge.BoundUrl}/bridge/status");
        badOriginReq.Headers.Add("Origin", "https://evil.example");
        badOriginReq.Headers.Add(HttpBridgeClient.SessionTokenHeaderName, bridge.SessionToken);
        using var badOriginResp = await http.SendAsync(badOriginReq);
        Assert.Equal(HttpStatusCode.Forbidden, badOriginResp.StatusCode);

        // Trusted origin + valid token -> 200 on allowlisted workflow list
        using var validReq = new HttpRequestMessage(HttpMethod.Get, $"{bridge.BoundUrl}/bridge/workflows");
        validReq.Headers.Add("Origin", "http://localhost:5280");
        validReq.Headers.Add(HttpBridgeClient.SessionTokenHeaderName, bridge.SessionToken);
        using var validResp = await http.SendAsync(validReq);
        Assert.Equal(HttpStatusCode.OK, validResp.StatusCode);
        var body = await validResp.Content.ReadAsStringAsync();
        Assert.Contains("CLI Test Workflow", body);

        await bridge.StopAsync();
    }

    /// <summary>Verifies <see cref="CliConsoleAgent"/> delegates commands to Core and prints structured output.</summary>
    [Fact]
    public async Task CliConsoleAgent_ExecutesWorkflowListAndServerCommands()
    {
        var apiOptions = new ServerApiOptions { BaseAddress = "http://192.168.3.2:5055/" };
        var output = new StringWriter();
        var input = new StringReader(string.Empty);

        var agent = new CliConsoleAgent(
            apiOptions,
            new StubConnectivityService(apiOptions),
            new StubCliWorkflowsClient(),
            new StubCliAuthoringClient(),
            new StubCliExecutionsClient(),
            new StubCliInferenceClient(),
            output,
            input);

        var listExit = await agent.ExecuteCommandAsync("workflows list");
        Assert.Equal(0, listExit);
        Assert.Contains("CLI Test Workflow", output.ToString());

        var badServerExit = await agent.ExecuteCommandAsync("server http://0.0.0.0:5055/");
        Assert.Equal(1, badServerExit);
    }

    /// <summary>Stub workflows client for CLI tests.</summary>
    private sealed class StubCliWorkflowsClient : IWorkflowsApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<IReadOnlyList<WorkflowSummaryResponse>>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Success(
            [
                new WorkflowSummaryResponse(Guid.NewGuid(), "CLI Test Workflow", "Desc", WorkflowStatus.Active, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)
            ]));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.", 404)));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> CreateAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(Guid id, UpdateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<IReadOnlyList<WorkflowRevisionResponse>>> GetRevisionsAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<WorkflowRevisionResponse>>.Success([]));

        /// <inheritdoc />
        public Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(ValidateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<ValidateWorkflowResponse>.Success(new ValidateWorkflowResponse(true, [])));
    }

    /// <summary>Stub authoring client for CLI tests.</summary>
    private sealed class StubCliAuthoringClient : IWorkflowAuthoringApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<WorkflowAuthoringCatalogResponse>> GetCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowAuthoringCatalogResponse>.Success(new WorkflowAuthoringCatalogResponse(DateTimeOffset.UtcNow, "default", [], [])));

        /// <inheritdoc />
        public Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(ValidateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<ValidateWorkflowResponse>.Success(new ValidateWorkflowResponse(true, [])));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> CreateAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(Guid workflowId, UpdateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowProposalResponse>> GenerateProposalAsync(GenerateWorkflowProposalRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowProposalResponse>.Failure(new ApiError(ApiErrorKind.ServiceUnavailable, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> ApproveProposalAsync(ApproveWorkflowProposalRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Validation, "Unused")));
    }

    /// <summary>Stub executions client for CLI tests.</summary>
    private sealed class StubCliExecutionsClient : IWorkflowExecutionsApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<WorkflowExecutionResponse>> StartLatestAsync(Guid workflowId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowExecutionResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowExecutionResponse>> StartRevisionAsync(Guid workflowId, Guid revisionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowExecutionResponse>.Failure(new ApiError(ApiErrorKind.Unexpected, "Unused")));

        /// <inheritdoc />
        public Task<ApiResult<IReadOnlyList<WorkflowExecutionResponse>>> ListByWorkflowAsync(Guid workflowId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<WorkflowExecutionResponse>>.Success([]));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowExecutionResponse>> GetByIdAsync(Guid executionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowExecutionResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowExecutionResponse>> CancelAsync(Guid executionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowExecutionResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.")));
    }

    /// <summary>Stub inference client for CLI tests.</summary>
    private sealed class StubCliInferenceClient : IInferenceApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<InferenceStatusResponse>.Success(new InferenceStatusResponse("Fake", InferenceProviderState.Ready, "m", true, true, true, DateTimeOffset.UtcNow, "OK")));

        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default) =>
            GetStatusAsync(cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<InferenceChatResponse>> ChatAsync(InferenceChatRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<InferenceChatResponse>.Success(new InferenceChatResponse("Fake", "m", "OK", 10, DateTimeOffset.UtcNow)));
    }

    /// <summary>Stub connectivity service for CLI tests.</summary>
    private sealed class StubConnectivityService(ServerApiOptions options) : IServerConnectivityService
    {
        /// <inheritdoc />
        public event Action? Changed
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public ServerConnectivitySnapshot CurrentSnapshot =>
            new(ServerConnectivityState.Connected, options.GetSafeDisplayAddress(), "Connected");

        /// <inheritdoc />
        public Task<ServerConnectivitySnapshot> CheckConnectivityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CurrentSnapshot);
    }
}
