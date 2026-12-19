using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies offline behavior of the Workflow Library pages, editor models, validation display,
/// archive confirmation, error handling, and duplicate submission prevention.
/// </summary>
public sealed class WorkflowLibraryTests : IAsyncLifetime
{
    /// <summary>
    /// Isolated bUnit context disposed asynchronously for MudBlazor services.
    /// </summary>
    private readonly BunitContext _context = new();

    /// <summary>
    /// Fake typed workflows API client registered in the test DI container.
    /// </summary>
    private readonly FakeWorkflowsApiClient _fakeWorkflows = new();

    /// <summary>
    /// Fake Elsa authoring API client registered in the test DI container.
    /// </summary>
    private readonly FakeWorkflowAuthoringApiClient _fakeAuthoring;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowLibraryTests"/> class.
    /// </summary>
    public WorkflowLibraryTests()
    {
        _fakeAuthoring = new FakeWorkflowAuthoringApiClient(_fakeWorkflows);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Web", "Browser (WebAssembly)"));
        _context.Services.AddAutoMauiClientShared(
            configure: options => options.HostName = "Test Host",
            configureApi: apiOptions => apiOptions.BaseAddress = "http://192.168.3.2:5055/");
        _context.Services.AddSingleton<IWorkflowsApiClient>(_fakeWorkflows);
        _context.Services.AddSingleton<IWorkflowAuthoringApiClient>(_fakeAuthoring);
    }

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that <see cref="Workflows"/> renders loaded workflow cards with status and revision metadata.
    /// </summary>
    [Fact]
    public void WorkflowsPage_RendersLoadedWorkflows()
    {
        var workflowId = Guid.NewGuid();
        _fakeWorkflows.ListHandler = _ => Task.FromResult(ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Success(
        [
            new WorkflowSummaryResponse(
                workflowId,
                "Morning Sync",
                "Synchronizes daily tasks",
                WorkflowStatus.Active,
                3,
                DateTimeOffset.UtcNow.AddDays(-2),
                DateTimeOffset.UtcNow)
        ]));

        var cut = _context.Render<Workflows>();

        Assert.NotNull(cut.Find($"[data-testid='workflow-card-{workflowId:D}']"));
        Assert.Contains("Morning Sync", cut.Markup);
        Assert.Contains("Rev 3", cut.Markup);
        Assert.Contains("Active", cut.Markup);
    }

    /// <summary>
    /// Verifies that <see cref="Workflows"/> renders an empty state when no workflows exist.
    /// </summary>
    [Fact]
    public void WorkflowsPage_WhenEmpty_RendersEmptyState()
    {
        _fakeWorkflows.ListHandler = _ => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Success([]));

        var cut = _context.Render<Workflows>();

        Assert.NotNull(cut.Find("[data-testid='empty-state']"));
        Assert.Contains("No workflows yet", cut.Markup);
    }

    /// <summary>
    /// Verifies that <see cref="Workflows"/> renders an error state on API failure and recovers on retry.
    /// </summary>
    [Fact]
    public void WorkflowsPage_OnApiError_RendersErrorAndRetries()
    {
        _fakeWorkflows.ListHandler = _ => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Failure(
                new ApiError(ApiErrorKind.NetworkUnavailable, "Unable to reach server.")));

        var cut = _context.Render<Workflows>();

        Assert.NotNull(cut.Find("[data-testid='error-state']"));
        Assert.Contains("Unable to reach server.", cut.Markup);

        _fakeWorkflows.ListHandler = _ => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Success([]));

        cut.Find("[data-testid='error-state'] button").Click();

        Assert.NotNull(cut.Find("[data-testid='empty-state']"));
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowDetail"/> renders workflow metadata, steps, and immutable revision history.
    /// </summary>
    [Fact]
    public void WorkflowDetailPage_RendersMetadataStepsAndRevisionHistory()
    {
        var workflowId = Guid.NewGuid();
        var detail = CreateSampleDetail(workflowId, "Nightly Backup", WorkflowStatus.Active, 2);

        _fakeWorkflows.GetByIdHandler = (_, _) => Task.FromResult(ApiResult<WorkflowDetailResponse>.Success(detail));
        _fakeWorkflows.GetRevisionsHandler = (_, _) => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowRevisionResponse>>.Success(
            [
                detail.LatestRevision with { RevisionNumber = 1 },
                detail.LatestRevision
            ]));

        var cut = _context.Render<WorkflowDetail>(parameters => parameters.Add(p => p.Id, workflowId));

        Assert.Contains("Nightly Backup", cut.Markup);
        Assert.Contains("Rev 2", cut.Find("[data-testid='workflow-detail-revision']").TextContent);
        Assert.NotNull(cut.Find("[data-testid='workflow-steps-panel']"));
        Assert.NotNull(cut.Find("[data-testid='workflow-revisions-panel']"));
        Assert.Contains("Rev 1", cut.Find("[data-testid='workflow-revisions-panel']").TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowDetail"/> renders a not-found state on HTTP 404.
    /// </summary>
    [Fact]
    public void WorkflowDetailPage_WhenNotFound_RendersEmptyNotFoundState()
    {
        _fakeWorkflows.GetByIdHandler = (_, _) => Task.FromResult(
            ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.", 404)));
        _fakeWorkflows.GetRevisionsHandler = (_, _) => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowRevisionResponse>>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.", 404)));

        var cut = _context.Render<WorkflowDetail>(parameters => parameters.Add(p => p.Id, Guid.NewGuid()));

        Assert.NotNull(cut.Find("[data-testid='empty-state']"));
        Assert.Contains("Workflow not found", cut.Markup);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowCreate"/> surfaces structured server validation errors from <c>POST /api/workflows/validate</c>.
    /// </summary>
    [Fact]
    public void WorkflowCreatePage_DisplaysServerValidationErrors()
    {
        _fakeWorkflows.ValidateHandler = (_, _) => Task.FromResult(
            ApiResult<ValidateWorkflowResponse>.Success(
                new ValidateWorkflowResponse(
                    IsValid: false,
                    Errors: [new WorkflowValidationErrorResponse("workflow.name.required", "name", "Workflow name is required.")])));

        var cut = _context.Render<WorkflowCreate>();

        cut.Find("[data-testid='validate-workflow-button']").Click();

        var errorPanel = cut.Find("[data-testid='workflow-validation-errors']");
        Assert.Contains("Workflow name is required.", errorPanel.TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowCreate"/> prevents accidental duplicate submissions while a create call is in flight.
    /// </summary>
    [Fact]
    public async Task WorkflowCreatePage_PreventsDuplicateSubmissionsWhileInFlight()
    {
        var createGate = new TaskCompletionSource<ApiResult<WorkflowDetailResponse>>();
        _fakeWorkflows.CreateHandler = (_, _) => createGate.Task;

        var cut = _context.Render<WorkflowCreate>();
        var submitButton = cut.Find("[data-testid='submit-workflow-button']");

        submitButton.Click();
        submitButton.Click();

        Assert.Equal(1, _fakeWorkflows.CreateCallCount);
        Assert.True(cut.Find("[data-testid='submit-workflow-button']").HasAttribute("disabled"));

        createGate.SetResult(ApiResult<WorkflowDetailResponse>.Success(
            CreateSampleDetail(Guid.NewGuid(), "Created Workflow", WorkflowStatus.Draft, 1)));
        await cut.InvokeAsync(() => Task.CompletedTask);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowEdit"/> preserves <see cref="UpdateWorkflowRequest.ExpectedRevisionNumber"/>
    /// and surfaces optimistic concurrency conflicts cleanly.
    /// </summary>
    [Fact]
    public void WorkflowEditPage_SendsExpectedRevisionAndHandlesConflict()
    {
        var workflowId = Guid.NewGuid();
        UpdateWorkflowRequest? capturedUpdate = null;

        _fakeWorkflows.GetByIdHandler = (_, _) => Task.FromResult(
            ApiResult<WorkflowDetailResponse>.Success(
                CreateSampleDetail(workflowId, "Sync Workflow", WorkflowStatus.Draft, 4)));

        _fakeWorkflows.UpdateHandler = (_, request, _) =>
        {
            capturedUpdate = request;
            return Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(
                new ApiError(ApiErrorKind.Conflict, "Workflow is at revision 5, not 4.", 409)));
        };

        var cut = _context.Render<WorkflowEdit>(parameters => parameters.Add(p => p.Id, workflowId));

        cut.Find("[data-testid='submit-workflow-button']").Click();

        Assert.NotNull(capturedUpdate);
        Assert.Equal(4, capturedUpdate!.ExpectedRevisionNumber);
        Assert.Contains("Reload latest revision", cut.Markup);
        Assert.Contains("Workflow is at revision 5, not 4.", cut.Find("[data-testid='workflow-validation-errors']").TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowDetail"/> requires confirmation before archiving via <c>PUT /api/workflows/{id}</c>.
    /// </summary>
    [Fact]
    public async Task WorkflowDetailPage_ArchiveRequiresConfirmationAndUpdatesStatusToArchived()
    {
        var workflowId = Guid.NewGuid();
        var detail = CreateSampleDetail(workflowId, "Retire Me", WorkflowStatus.Active, 2);
        UpdateWorkflowRequest? capturedUpdate = null;

        _fakeWorkflows.GetByIdHandler = (_, _) => Task.FromResult(ApiResult<WorkflowDetailResponse>.Success(detail));
        _fakeWorkflows.GetRevisionsHandler = (_, _) => Task.FromResult(
            ApiResult<IReadOnlyList<WorkflowRevisionResponse>>.Success([detail.LatestRevision]));
        _fakeWorkflows.UpdateHandler = (_, req, _) =>
        {
            capturedUpdate = req;
            detail = CreateSampleDetail(workflowId, "Retire Me", WorkflowStatus.Archived, 3);
            return Task.FromResult(ApiResult<WorkflowDetailResponse>.Success(detail));
        };

        var dialogProvider = _context.Render<MudDialogProvider>();
        var cut = _context.Render<WorkflowDetail>(parameters => parameters.Add(p => p.Id, workflowId));

        cut.Find("[data-testid='archive-workflow-button']").Click();
        Assert.Null(capturedUpdate);

        dialogProvider.Find("[data-testid='confirm-archive-button']").Click();
        await cut.InvokeAsync(() => Task.CompletedTask);

        Assert.NotNull(capturedUpdate);
        Assert.Equal(WorkflowStatus.Archived, capturedUpdate!.Status);
        Assert.Equal(2, capturedUpdate.ExpectedRevisionNumber);
    }

    /// <summary>
    /// Verifies that <see cref="WorkflowEditorModel"/> maps cleanly between detail DTOs and API request contracts.
    /// </summary>
    [Fact]
    public void WorkflowEditorModel_RoundTripsStepsAndParameters()
    {
        var detail = CreateSampleDetail(Guid.NewGuid(), "Sample", WorkflowStatus.Active, 2);
        var model = WorkflowEditorModel.FromDetail(detail);

        var update = model.ToUpdateRequest();

        Assert.Equal("Sample", update.Name);
        Assert.Equal(WorkflowStatus.Active, update.Status);
        Assert.Equal(2, update.ExpectedRevisionNumber);
        Assert.Single(update.Steps);
        Assert.Equal("step-1", update.Steps[0].Id);
        Assert.Equal("delay", update.Steps[0].ActivityType);
        Assert.Equal("500", update.Steps[0].Parameters!["milliseconds"]);
    }

    /// <summary>
    /// Creates a sample <see cref="WorkflowDetailResponse"/> fixture.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="name">The workflow name.</param>
    /// <param name="status">The lifecycle status.</param>
    /// <param name="revisionNumber">The current revision number.</param>
    /// <returns>The constructed <see cref="WorkflowDetailResponse"/>.</returns>
    private static WorkflowDetailResponse CreateSampleDetail(
        Guid id,
        string name,
        WorkflowStatus status,
        int revisionNumber)
    {
        var now = DateTimeOffset.UtcNow;
        var revision = new WorkflowRevisionResponse(
            Guid.NewGuid(),
            id,
            revisionNumber,
            name,
            "Sample workflow description",
            [
                new WorkflowStepDto
                {
                    Id = "step-1",
                    ActivityType = "delay",
                    Name = "Pause briefly",
                    Parameters = new Dictionary<string, string> { ["milliseconds"] = "500" }
                }
            ],
            now);

        return new WorkflowDetailResponse(id, name, "Sample workflow description", status, revisionNumber, now, now, revision);
    }

    /// <summary>
    /// Controllable offline double for <see cref="IWorkflowsApiClient"/>.
    /// </summary>
    private sealed class FakeWorkflowsApiClient : IWorkflowsApiClient
    {
        /// <summary>
        /// Gets the number of <see cref="CreateAsync"/> invocations.
        /// </summary>
        public int CreateCallCount { get; private set; }

        /// <summary>
        /// Gets or sets the handler for <see cref="ListAsync"/>.
        /// </summary>
        public Func<CancellationToken, Task<ApiResult<IReadOnlyList<WorkflowSummaryResponse>>>> ListHandler { get; set; } =
            _ => Task.FromResult(ApiResult<IReadOnlyList<WorkflowSummaryResponse>>.Success([]));

        /// <summary>
        /// Gets or sets the handler for <see cref="GetByIdAsync"/>.
        /// </summary>
        public Func<Guid, CancellationToken, Task<ApiResult<WorkflowDetailResponse>>> GetByIdHandler { get; set; } =
            (_, _) => Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.", 404)));

        /// <summary>
        /// Gets or sets the handler for <see cref="CreateAsync"/>.
        /// </summary>
        public Func<CreateWorkflowRequest, CancellationToken, Task<ApiResult<WorkflowDetailResponse>>> CreateHandler { get; set; } =
            (req, _) => Task.FromResult(ApiResult<WorkflowDetailResponse>.Success(
                CreateSampleDetail(Guid.NewGuid(), req.Name, WorkflowStatus.Draft, 1)));

        /// <summary>
        /// Gets or sets the handler for <see cref="UpdateAsync"/>.
        /// </summary>
        public Func<Guid, UpdateWorkflowRequest, CancellationToken, Task<ApiResult<WorkflowDetailResponse>>> UpdateHandler { get; set; } =
            (id, req, _) => Task.FromResult(ApiResult<WorkflowDetailResponse>.Success(
                CreateSampleDetail(id, req.Name, req.Status ?? WorkflowStatus.Draft, (req.ExpectedRevisionNumber ?? 1) + 1)));

        /// <summary>
        /// Gets or sets the handler for <see cref="GetRevisionsAsync"/>.
        /// </summary>
        public Func<Guid, CancellationToken, Task<ApiResult<IReadOnlyList<WorkflowRevisionResponse>>>> GetRevisionsHandler { get; set; } =
            (_, _) => Task.FromResult(ApiResult<IReadOnlyList<WorkflowRevisionResponse>>.Success([]));

        /// <summary>
        /// Gets or sets the handler for <see cref="ValidateAsync"/>.
        /// </summary>
        public Func<ValidateWorkflowRequest, CancellationToken, Task<ApiResult<ValidateWorkflowResponse>>> ValidateHandler { get; set; } =
            (_, _) => Task.FromResult(ApiResult<ValidateWorkflowResponse>.Success(new ValidateWorkflowResponse(true, [])));

        /// <inheritdoc />
        public Task<ApiResult<IReadOnlyList<WorkflowSummaryResponse>>> ListAsync(CancellationToken cancellationToken = default) =>
            ListHandler(cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            GetByIdHandler(id, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> CreateAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
        {
            CreateCallCount++;
            return CreateHandler(request, cancellationToken);
        }

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(Guid id, UpdateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            UpdateHandler(id, request, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<IReadOnlyList<WorkflowRevisionResponse>>> GetRevisionsAsync(Guid id, CancellationToken cancellationToken = default) =>
            GetRevisionsHandler(id, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(ValidateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            ValidateHandler(request, cancellationToken);
    }

    /// <summary>
    /// Controllable offline double for <see cref="IWorkflowAuthoringApiClient"/> delegating CRUD/validation to <see cref="FakeWorkflowsApiClient"/>.
    /// </summary>
    /// <param name="workflowsClient">Backing fake workflows client.</param>
    private sealed class FakeWorkflowAuthoringApiClient(FakeWorkflowsApiClient workflowsClient) : IWorkflowAuthoringApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<WorkflowAuthoringCatalogResponse>> GetCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowAuthoringCatalogResponse>.Success(
                new WorkflowAuthoringCatalogResponse(
                    DateTimeOffset.UtcNow,
                    "default",
                    [
                        new WorkflowAuthoringActionMetadata(
                            "delay",
                            "Delay",
                            "Pause execution",
                            "BuiltIn",
                            null,
                            null,
                            null,
                            "Server",
                            true,
                            [new WorkflowAuthoringParameterMetadata("milliseconds", "integer", true, "Delay ms", "500", [], false)],
                            [],
                            [])
                    ],
                    [])));

        /// <inheritdoc />
        public Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(ValidateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            workflowsClient.ValidateAsync(request, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> CreateAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            workflowsClient.CreateAsync(request, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(Guid workflowId, UpdateWorkflowRequest request, CancellationToken cancellationToken = default) =>
            workflowsClient.UpdateAsync(workflowId, request, cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<WorkflowProposalResponse>> GenerateProposalAsync(GenerateWorkflowProposalRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowProposalResponse>.Failure(new ApiError(ApiErrorKind.ServiceUnavailable, "Not configured.")));

        /// <inheritdoc />
        public Task<ApiResult<WorkflowDetailResponse>> ApproveProposalAsync(ApproveWorkflowProposalRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<WorkflowDetailResponse>.Failure(new ApiError(ApiErrorKind.Validation, "Not approved.")));
    }
}
