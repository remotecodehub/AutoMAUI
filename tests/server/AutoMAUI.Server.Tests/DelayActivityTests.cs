using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using DomainWorkflowStatus = AutoMAUI.Server.Domain.Workflows.WorkflowStatus;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies <c>delay</c> activity validation, asynchronous waiting, cancellation, and execution timeout interaction.
/// </summary>
public sealed class DelayActivityTests : IDisposable
{
    /// <summary>
    /// Temporary SQLite database files allocated by tests.
    /// </summary>
    private readonly List<string> _tempFiles = [];

    /// <summary>
    /// Ensures catalog validation enforces minimum and maximum delay duration bounds and rejects invalid values.
    /// </summary>
    [Fact]
    public void Catalog_EnforcesDelayDurationBounds()
    {
        var catalog = new DefaultActivityCatalog(
            Options.Create(new HttpActivityOptions()),
            Options.Create(new DelayActivityOptions
            {
                MinDurationMilliseconds = 10,
                MaxDurationMilliseconds = 500
            }),
            new HttpDestinationPolicy(
                Options.Create(new HttpActivityOptions()),
                new SystemHostAddressResolver()));

        Assert.True(catalog.ValidateStepsForExecution([
            new WorkflowStep("step-1", "delay", "Valid delay", new Dictionary<string, string> { ["durationMs"] = "50" })
        ]).IsValid);

        Assert.False(catalog.ValidateStepsForExecution([
            new WorkflowStep("step-1", "delay", "Below min", new Dictionary<string, string> { ["durationMs"] = "5" })
        ]).IsValid);

        Assert.False(catalog.ValidateStepsForExecution([
            new WorkflowStep("step-1", "delay", "Above max", new Dictionary<string, string> { ["durationMs"] = "501" })
        ]).IsValid);

        Assert.False(catalog.ValidateStepsForExecution([
            new WorkflowStep("step-1", "delay", "Non-numeric", new Dictionary<string, string> { ["durationMs"] = "abc" })
        ]).IsValid);
    }

    /// <summary>
    /// Ensures a valid short delay completes deterministically through Elsa and persists Completed status.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DelayActivity_WithValidDuration_CompletesSuccessfully()
    {
        await using var provider = await BuildProviderAsync(executionTimeoutSeconds: 10);

        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var workflow = CreateActiveDelayWorkflow("Short Delay", "25");
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);

        Assert.True(result.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Completed, result.Value!.Status);
    }

    /// <summary>
    /// Ensures a running delay respects caller cancellation and persists Canceled status.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DelayActivity_WhenCanceled_PersistsCanceledStatus()
    {
        await using var provider = await BuildProviderAsync(executionTimeoutSeconds: 30);

        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var workflow = CreateActiveDelayWorkflow("Cancelable Delay", "15000");
        await workflowRepo.AddAsync(workflow);

        using var cts = new CancellationTokenSource();
        var runTask = executionService.StartLatestAsync(workflow.Id.Value, cts.Token);

        for (var attempt = 0; attempt < 100 && !runTask.IsCompleted; attempt++)
        {
            await using var pollScope = provider.CreateAsyncScope();
            var pollRepo = pollScope.ServiceProvider.GetRequiredService<IWorkflowExecutionRepository>();
            var records = await pollRepo.ListByWorkflowIdAsync(workflow.Id);
            if (records.Any(static record => record.Status == WorkflowExecutionStatus.Running))
            {
                cts.Cancel();
                break;
            }

            await Task.Delay(25);
        }

        var result = await runTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(result.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Canceled, result.Value!.Status);
    }

    /// <summary>
    /// Ensures a delay longer than <see cref="WorkflowExecutionOptions.ExecutionTimeoutSeconds"/> is canceled by execution timeout.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DelayActivity_ExceedingExecutionTimeout_CancelsCleanly()
    {
        await using var provider = await BuildProviderAsync(executionTimeoutSeconds: 1);

        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var workflow = CreateActiveDelayWorkflow("Timed-Out Delay", "10000");
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);

        Assert.True(result.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Canceled, result.Value!.Status);
    }

    /// <summary>
    /// Runs multiple concurrent delayed workflows with short execution timeouts and manual cancellations
    /// to ensure Elsa's cancellation callbacks never throw unhandled <c>Cannot transition from Faulted to Cancelled</c> crashes.
    /// </summary>
    /// <returns>A task representing the asynchronous parallel stress test.</returns>
    [Fact]
    public async Task DelayActivity_ParallelTimeoutsAndManualCancellations_CompleteWithoutHostCrash()
    {
        await using var provider = await BuildProviderAsync(executionTimeoutSeconds: 1);

        var workflowIds = new List<Guid>();
        await using (var seedScope = provider.CreateAsyncScope())
        {
            var workflowRepo = seedScope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
            for (var index = 0; index < 6; index++)
            {
                var workflow = CreateActiveDelayWorkflow($"Parallel Delay {index}", "5000");
                await workflowRepo.AddAsync(workflow);
                workflowIds.Add(workflow.Id.Value);
            }
        }

        var tasks = workflowIds.Select(async (workflowId, index) =>
        {
            await using var scope = provider.CreateAsyncScope();
            var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

            using var cts = new CancellationTokenSource();
            if (index % 2 == 0)
            {
                cts.CancelAfter(TimeSpan.FromMilliseconds(350 + (index * 40)));
            }

            try
            {
                var result = await executionService.StartLatestAsync(workflowId, cts.Token);
                Assert.True(result.IsSuccess, result.ErrorMessage);
                Assert.Equal(WorkflowExecutionStatus.Canceled, result.Value!.Status);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // Acceptable if caller cancellation fired before workflow persistence completed.
            }
        });

        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Cleans up temporary SQLite database files created by tests.
    /// </summary>
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in _tempFiles)
        {
            if (File.Exists(path))
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    /// <summary>
    /// Builds a migrated DI container with the specified execution timeout.
    /// </summary>
    /// <param name="executionTimeoutSeconds">The execution timeout in seconds.</param>
    /// <returns>An initialized <see cref="ServiceProvider"/>.</returns>
    private async Task<ServiceProvider> BuildProviderAsync(int executionTimeoutSeconds)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"automaui-delay-test-{Guid.NewGuid():N}.db");
        _tempFiles.Add(dbPath);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={dbPath}",
                ["WorkflowExecution:ExecutionTimeoutSeconds"] = executionTimeoutSeconds.ToString(),
                ["Automation:Delay:MinDurationMilliseconds"] = "0",
                ["Automation:Delay:MaxDurationMilliseconds"] = "30000"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostApplicationLifetime, FakeHostApplicationLifetime>();
        services.AddAutoMauiServer(configuration);

        var provider = services.BuildServiceProvider();
        await using var initScope = provider.CreateAsyncScope();
        await initScope.ServiceProvider.GetRequiredService<IWorkflowDatabaseInitializer>().InitializeAsync();

        return provider;
    }

    /// <summary>
    /// Creates an active workflow containing a single <c>delay</c> step.
    /// </summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="durationMs">The delay duration string in milliseconds.</param>
    /// <returns>An active <see cref="WorkflowDefinition"/>.</returns>
    private static WorkflowDefinition CreateActiveDelayWorkflow(string name, string durationMs)
    {
        var now = DateTimeOffset.UtcNow;
        var workflow = WorkflowDefinition.Create(
            name,
            null,
            [new WorkflowStep("step-1", "delay", "Wait", new Dictionary<string, string> { ["durationMs"] = durationMs })],
            now);
        workflow.CreateRevision(name, "Active", workflow.LatestRevision.Steps, now, DomainWorkflowStatus.Active);
        return workflow;
    }
}
