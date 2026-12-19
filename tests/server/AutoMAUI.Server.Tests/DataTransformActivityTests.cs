using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using DomainWorkflowStatus = AutoMAUI.Server.Domain.Workflows.WorkflowStatus;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies all declarative <c>data.transform</c> operations, boundary conditions, validation, and output propagation.
/// </summary>
public sealed class DataTransformActivityTests : IDisposable
{
    /// <summary>
    /// Temporary SQLite database files allocated during tests.
    /// </summary>
    private readonly List<string> _tempFiles = [];

    /// <summary>
    /// Executes every supported declarative transformation operation in sequence and verifies deterministic outputs and propagation.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task AllSupportedOperations_ExecuteDeterministicallyAndPropagateOutputs()
    {
        var steps = new[]
        {
            new WorkflowStep("s1", "data.transform", "Trim", new Dictionary<string, string>
            {
                ["operation"] = "trim",
                ["input"] = "  AutoMAUI  ",
                ["outputKey"] = "trimmed"
            }),
            new WorkflowStep("s2", "data.transform", "Uppercase", new Dictionary<string, string>
            {
                ["operation"] = "uppercase",
                ["input"] = "{{trimmed}}",
                ["outputKey"] = "upper"
            }),
            new WorkflowStep("s3", "data.transform", "Lowercase", new Dictionary<string, string>
            {
                ["operation"] = "lowercase",
                ["input"] = "{{upper}}",
                ["outputKey"] = "lower"
            }),
            new WorkflowStep("s4", "data.transform", "Concat", new Dictionary<string, string>
            {
                ["operation"] = "concat",
                ["left"] = "{{lower}}",
                ["separator"] = "-",
                ["right"] = "v4",
                ["outputKey"] = "joined"
            }),
            new WorkflowStep("s5", "data.transform", "Format", new Dictionary<string, string>
            {
                ["operation"] = "format",
                ["template"] = "App={app};Ver={ver}",
                ["values"] = """{"app":"{{joined}}","ver":"1"}""",
                ["outputKey"] = "formatted"
            }),
            new WorkflowStep("s6", "data.transform", "Add", new Dictionary<string, string>
            {
                ["operation"] = "add",
                ["left"] = "10.5",
                ["right"] = "4.5",
                ["outputKey"] = "sum"
            }),
            new WorkflowStep("s7", "data.transform", "Subtract", new Dictionary<string, string>
            {
                ["operation"] = "subtract",
                ["left"] = "{{sum}}",
                ["right"] = "3",
                ["outputKey"] = "diff"
            }),
            new WorkflowStep("s8", "data.transform", "Multiply", new Dictionary<string, string>
            {
                ["operation"] = "multiply",
                ["left"] = "{{diff}}",
                ["right"] = "2",
                ["outputKey"] = "prod"
            }),
            new WorkflowStep("s9", "data.transform", "Divide", new Dictionary<string, string>
            {
                ["operation"] = "divide",
                ["left"] = "{{prod}}",
                ["right"] = "4",
                ["outputKey"] = "quot"
            }),
            new WorkflowStep("s10", "data.transform", "JSON select", new Dictionary<string, string>
            {
                ["operation"] = "json.select",
                ["input"] = """{"meta":{"owner":"platform","count":7}}""",
                ["propertyPath"] = "meta.owner",
                ["outputKey"] = "owner"
            }),
            new WorkflowStep("s11", "core.log", "Log final output", new Dictionary<string, string>
            {
                ["message"] = "Completed for {{owner}}: {{formatted}}"
            })
        };

        var execution = await ExecuteWorkflowAsync("All Transforms", steps);

        Assert.Equal(WorkflowExecutionStatus.Completed, execution.Status);
        Assert.Equal("AutoMAUI", execution.Outputs["trimmed"]);
        Assert.Equal("AUTOMAUi".ToUpperInvariant(), execution.Outputs["upper"]);
        Assert.Equal("automaui", execution.Outputs["lower"]);
        Assert.Equal("automaui-v4", execution.Outputs["joined"]);
        Assert.Equal("App=automaui-v4;Ver=1", execution.Outputs["formatted"]);
        Assert.Equal("15.0", execution.Outputs["sum"]);
        Assert.Equal("12.0", execution.Outputs["diff"]);
        Assert.Equal("24.0", execution.Outputs["prod"]);
        Assert.Equal("6.0", execution.Outputs["quot"]);
        Assert.Equal("platform", execution.Outputs["owner"]);
    }

    /// <summary>
    /// Ensures division by zero, numeric overflow, and missing JSON properties fail safely with clear diagnostics.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task BoundaryAndErrorCases_FailSafelyWithClearDiagnostics()
    {
        var divideByZero = await ExecuteWorkflowAsync("Divide By Zero", [
            new WorkflowStep("s1", "data.transform", "Divide", new Dictionary<string, string>
            {
                ["operation"] = "divide",
                ["left"] = "10",
                ["right"] = "0"
            })
        ]);
        Assert.Equal(WorkflowExecutionStatus.Failed, divideByZero.Status);
        Assert.Contains("division by zero", divideByZero.FailureMessage!, StringComparison.OrdinalIgnoreCase);

        var overflow = await ExecuteWorkflowAsync("Decimal Overflow", [
            new WorkflowStep("s1", "data.transform", "Multiply", new Dictionary<string, string>
            {
                ["operation"] = "multiply",
                ["left"] = decimal.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["right"] = "2"
            })
        ]);
        Assert.Equal(WorkflowExecutionStatus.Failed, overflow.Status);
        Assert.Contains("overflow", overflow.FailureMessage!, StringComparison.OrdinalIgnoreCase);

        var missingProperty = await ExecuteWorkflowAsync("Missing JSON Property", [
            new WorkflowStep("s1", "data.transform", "Select", new Dictionary<string, string>
            {
                ["operation"] = "json.select",
                ["input"] = """{"meta":{"owner":"platform"}}""",
                ["propertyPath"] = "meta.missing"
            })
        ]);
        Assert.Equal(WorkflowExecutionStatus.Failed, missingProperty.Status);
        Assert.Contains("missing", missingProperty.FailureMessage!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ensures unsupported transform operations are rejected during pre-execution validation.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task UnsupportedOperation_IsRejectedBeforeExecution()
    {
        await using var provider = await BuildProviderAsync();
        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var now = DateTimeOffset.UtcNow;
        var workflow = WorkflowDefinition.Create(
            "Invalid Transform",
            null,
            [new WorkflowStep("s1", "data.transform", "Eval", new Dictionary<string, string> { ["operation"] = "eval.js" })],
            now);
        workflow.CreateRevision(workflow.Name, "Active", workflow.LatestRevision.Steps, now, DomainWorkflowStatus.Active);
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Validation, result.ErrorKind);
        Assert.Contains(result.ValidationErrors, static error => error.Code == "workflow.transform.operation.unsupported");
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
    /// Creates an active workflow with the supplied steps and executes it through Elsa and SQLite.
    /// </summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="steps">The steps to execute.</param>
    /// <returns>The persisted <see cref="WorkflowExecutionRecord"/>.</returns>
    private async Task<WorkflowExecutionRecord> ExecuteWorkflowAsync(string name, IReadOnlyList<WorkflowStep> steps)
    {
        await using var provider = await BuildProviderAsync();
        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var now = DateTimeOffset.UtcNow;
        var workflow = WorkflowDefinition.Create(name, null, steps, now);
        workflow.CreateRevision(name, "Active", steps, now, DomainWorkflowStatus.Active);
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    /// <summary>
    /// Builds a migrated DI container for data transformation tests.
    /// </summary>
    /// <returns>An initialized <see cref="ServiceProvider"/>.</returns>
    private async Task<ServiceProvider> BuildProviderAsync()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"automaui-transform-test-{Guid.NewGuid():N}.db");
        _tempFiles.Add(dbPath);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={dbPath}"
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
}
