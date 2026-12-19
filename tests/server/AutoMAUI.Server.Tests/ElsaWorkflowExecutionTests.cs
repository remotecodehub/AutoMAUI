using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Elsa.Workflows;
using Elsa.Workflows.Activities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using DomainWorkflowStatus = AutoMAUI.Server.Domain.Workflows.WorkflowStatus;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Integration tests verifying Elsa registration, workflow translation, execution, cancellation propagation, and persistence.
/// </summary>
public sealed class ElsaWorkflowExecutionTests : IDisposable
{
    /// <summary>
    /// Isolated temporary SQLite database file path for this test instance.
    /// </summary>
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"automaui-elsa-test-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Verifies that Elsa workflow translation preserves revision identity, step order, and rejects unsupported activities.
    /// </summary>
    [Fact]
    public void Translator_PreservesStepOrderAndRejectsUnsupportedActivities()
    {
        var catalog = new DefaultActivityCatalog();
        var translator = new ElsaWorkflowTranslator(catalog);
        var now = new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero);

        var validWorkflow = WorkflowDefinition.Create(
            "Ordered Translation",
            "Translates two steps in order",
            [
                new WorkflowStep("step-a", "core.noop", "First"),
                new WorkflowStep("step-b", "core.log", "Second", new Dictionary<string, string> { ["message"] = "Step B" })
            ],
            now);

        var elsaWorkflow = translator.Translate(validWorkflow.LatestRevision);

        Assert.Equal(validWorkflow.Id.ToString(), elsaWorkflow.Identity.DefinitionId);
        Assert.Equal(validWorkflow.LatestRevision.Id.ToString(), elsaWorkflow.Identity.Id);
        Assert.Equal(1, elsaWorkflow.Identity.Version);

        var sequence = Assert.IsType<Sequence>(elsaWorkflow.Root);
        Assert.Equal(2, sequence.Activities.Count);
        Assert.Equal("step-a", sequence.Activities.ElementAt(0).Id);
        Assert.Equal("step-b", sequence.Activities.ElementAt(1).Id);

        var unsupportedWorkflow = WorkflowDefinition.Create(
            "Unsupported Step",
            null,
            [new WorkflowStep("step-1", "workflow.subflow", "Planned subflow")],
            now);

        var exception = Assert.Throws<WorkflowDomainException>(
            () => translator.Translate(unsupportedWorkflow.LatestRevision));
        Assert.Contains(exception.Errors, static error => error.Code == "workflow.activity.not_implemented");
    }

    /// <summary>
    /// Verifies end-to-end Elsa execution through DI, persisting Completed status and runtime correlation ID in SQLite.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ElsaExecution_RunsTranslatedWorkflowAndPersistsCompletedState()
    {
        await using var provider = await BuildServiceProviderAsync();

        Guid workflowId;
        Guid executionId;

        await using (var scope = provider.CreateAsyncScope())
        {
            var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
            var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

            var now = new DateTimeOffset(2026, 12, 19, 11, 10, 0, TimeSpan.Zero);
            var workflow = WorkflowDefinition.Create(
                "Elsa Complete Flow",
                "Executes core.noop and core.log",
                [
                    new WorkflowStep("step-1", "core.noop", "Start", new Dictionary<string, string> { ["label"] = "init" }),
                    new WorkflowStep("step-2", "core.log", "Emit log", new Dictionary<string, string> { ["message"] = "Execution ok" })
                ],
                now);
            workflow.CreateRevision(
                "Elsa Complete Flow",
                "Active revision",
                workflow.LatestRevision.Steps,
                now.AddSeconds(1),
                DomainWorkflowStatus.Active);

            await workflowRepo.AddAsync(workflow);
            workflowId = workflow.Id.Value;

            var startResult = await executionService.StartLatestAsync(workflowId);
            Assert.True(startResult.IsSuccess);
            Assert.NotNull(startResult.Value);
            Assert.Equal(WorkflowExecutionStatus.Completed, startResult.Value.Status);
            Assert.Equal(2, startResult.Value.RevisionNumber);
            Assert.False(string.IsNullOrWhiteSpace(startResult.Value.RuntimeInstanceId));
            Assert.NotNull(startResult.Value.StartedAtUtc);
            Assert.NotNull(startResult.Value.CompletedAtUtc);

            executionId = startResult.Value.Id.Value;
        }

        await using (var verifyScope = provider.CreateAsyncScope())
        {
            var executionRepo = verifyScope.ServiceProvider.GetRequiredService<IWorkflowExecutionRepository>();
            var persisted = await executionRepo.GetByIdAsync(new WorkflowExecutionId(executionId));

            Assert.NotNull(persisted);
            Assert.Equal(WorkflowExecutionStatus.Completed, persisted.Status);
            Assert.Equal(workflowId, persisted.WorkflowId.Value);
            Assert.False(string.IsNullOrWhiteSpace(persisted.RuntimeInstanceId));
        }
    }

    /// <summary>
    /// Verifies that requesting cancellation propagates into an in-flight Elsa activity and persists Canceled status.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ElsaExecution_PropagatesCancellationToRunningActivityAndPersistsCanceled()
    {
        var startedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overrides = new Dictionary<string, Func<WorkflowStep, IActivity>>(StringComparer.OrdinalIgnoreCase)
        {
            ["core.noop"] = static _ => null!
        };
        overrides["core.noop"] = _ => new TestCancelableActivity(startedSignal);

        await using var provider = await BuildServiceProviderAsync(overrides);
        using var lifetime = new FakeHostApplicationLifetime();

        var workflow = WorkflowDefinition.Create(
            "Cancelable Elsa Flow",
            null,
            [new WorkflowStep("step-1", "core.noop", "Wait for cancel")],
            DateTimeOffset.UtcNow);
        workflow.CreateRevision(
            workflow.Name,
            "Active",
            workflow.LatestRevision.Steps,
            DateTimeOffset.UtcNow,
            DomainWorkflowStatus.Active);

        await using (var setupScope = provider.CreateAsyncScope())
        {
            var workflowRepo = setupScope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
            await workflowRepo.AddAsync(workflow);
        }

        var execution = WorkflowExecutionRecord.CreatePending(workflow.LatestRevision, DateTimeOffset.UtcNow);
        await using (var recordScope = provider.CreateAsyncScope())
        {
            var executionRepo = recordScope.ServiceProvider.GetRequiredService<IWorkflowExecutionRepository>();
            await executionRepo.AddAsync(execution);
        }

        var engine = new ElsaWorkflowExecutionEngine(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ElsaWorkflowTranslator>(),
            Options.Create(new WorkflowExecutionOptions { ExecutionTimeoutSeconds = 30 }),
            lifetime,
            TimeProvider.System,
            NullLogger<ElsaWorkflowExecutionEngine>.Instance);

        var runTask = engine.ExecuteAsync(execution, workflow.LatestRevision);
        await startedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var signaled = await engine.RequestCancellationAsync(execution.Id);
        Assert.True(signaled);

        var outcome = await runTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(WorkflowExecutionStatus.Canceled, outcome.FinalStatus);
        Assert.NotNull(outcome.CompletedAtUtc);
    }

    /// <summary>
    /// Verifies that an unhandled exception inside an Elsa activity results in a safe Failed outcome without leaking internals.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ElsaExecution_WhenActivityFaults_ReturnsSafeFailedOutcome()
    {
        var overrides = new Dictionary<string, Func<WorkflowStep, IActivity>>(StringComparer.OrdinalIgnoreCase)
        {
            ["core.noop"] = static _ => new TestFaultingActivity()
        };

        await using var provider = await BuildServiceProviderAsync(overrides);

        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var now = DateTimeOffset.UtcNow;
        var workflow = WorkflowDefinition.Create(
            "Faulting Elsa Flow",
            null,
            [new WorkflowStep("step-1", "core.noop", "Fault step")],
            now);
        workflow.CreateRevision(workflow.Name, "Active", workflow.LatestRevision.Steps, now, DomainWorkflowStatus.Active);
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(WorkflowExecutionStatus.Failed, result.Value.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.FailureMessage));
        Assert.DoesNotContain("Internal sensitive Elsa activity exception", result.Value.FailureMessage!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Releases SQLite pools and removes the isolated temporary database file.
    /// </summary>
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
        {
            try
            {
                File.Delete(_databasePath);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// Builds and migrates a full DI service provider using <see cref="ServerCompositionExtensions.AddAutoMauiServer"/>.
    /// </summary>
    /// <param name="activityOverrides">Optional test activity factory overrides.</param>
    /// <returns>An initialized <see cref="ServiceProvider"/>.</returns>
    private async Task<ServiceProvider> BuildServiceProviderAsync(
        IReadOnlyDictionary<string, Func<WorkflowStep, IActivity>>? activityOverrides = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                ["Database:AutoMigrateOnStartup"] = "true"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostApplicationLifetime, FakeHostApplicationLifetime>();
        services.AddAutoMauiServer(configuration);

        if (activityOverrides is not null)
        {
            services.AddSingleton(provider => new ElsaWorkflowTranslator(
                provider.GetRequiredService<IActivityCatalog>(),
                activityOverrides));
        }

        var provider = services.BuildServiceProvider();

        await using var scope = provider.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<IWorkflowDatabaseInitializer>();
        await initializer.InitializeAsync();

        return provider;
    }
}
