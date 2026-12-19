using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies SQLite persistence, EF Core migrations, constraints, and cross-context consistency.
/// </summary>
public sealed class SqliteWorkflowPersistenceTests : IDisposable
{
    /// <summary>
    /// Isolated temporary SQLite database file path for this test instance.
    /// </summary>
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"automaui-persistence-test-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Ensures database initialization applies migrations cleanly with no pending model changes and preserves data across re-initialization.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task InitializeAsync_AppliesMigrationsNonDestructivelyAndMatchesModel()
    {
        await using (var context = CreateDbContext())
        {
            var initializer = new SqliteDatabaseInitializer(context);
            await initializer.InitializeAsync();

            Assert.False(context.Database.HasPendingModelChanges());

            var repository = new EfWorkflowRepository(context);
            var workflow = WorkflowDefinition.Create(
                "Persisted Flow",
                "Survives re-initialization",
                [new WorkflowStep("step-1", "delay", "Wait")],
                new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero));

            await repository.AddAsync(workflow);
        }

        await using (var reopenedContext = CreateDbContext())
        {
            var initializer = new SqliteDatabaseInitializer(reopenedContext);
            await initializer.InitializeAsync();

            var repository = new EfWorkflowRepository(reopenedContext);
            var workflows = await repository.ListAsync();

            Assert.Single(workflows);
            Assert.Equal("Persisted Flow", workflows[0].Name);
        }
    }

    /// <summary>
    /// Ensures workflows and immutable revisions persist accurately and remain ordered after reopening a new database context.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task AddAndAddRevision_PersistConsistentlyAcrossReopenedContext()
    {
        var t1 = new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(10);
        WorkflowId workflowId;

        await using (var context = CreateDbContext())
        {
            await new SqliteDatabaseInitializer(context).InitializeAsync();
            var repository = new EfWorkflowRepository(context);

            var workflow = WorkflowDefinition.Create(
                "Billing Flow",
                "Initial revision",
                [new WorkflowStep("step-1", "delay", "Wait", new Dictionary<string, string> { ["seconds"] = "10" })],
                t1);

            workflowId = workflow.Id;
            await repository.AddAsync(workflow);
        }

        await using (var updateContext = CreateDbContext())
        {
            var repository = new EfWorkflowRepository(updateContext);
            var loaded = await repository.GetByIdAsync(workflowId);
            Assert.NotNull(loaded);

            var revision2 = loaded.CreateRevision(
                "Billing Flow Updated",
                "Second revision",
                [
                    new WorkflowStep("step-1", "delay", "Wait", new Dictionary<string, string> { ["seconds"] = "10" }),
                    new WorkflowStep("step-2", "http.request", "Post webhook", new Dictionary<string, string> { ["method"] = "POST" })
                ],
                t2,
                WorkflowStatus.Active);

            await repository.AddRevisionAsync(loaded, revision2);
        }

        await using (var verifyContext = CreateDbContext())
        {
            var repository = new EfWorkflowRepository(verifyContext);
            var loaded = await repository.GetByIdAsync(workflowId);
            var revisions = await repository.GetRevisionsAsync(workflowId);

            Assert.NotNull(loaded);
            Assert.NotNull(revisions);
            Assert.Equal("Billing Flow Updated", loaded.Name);
            Assert.Equal(WorkflowStatus.Active, loaded.Status);
            Assert.Equal(2, loaded.CurrentRevisionNumber);
            Assert.Equal(2, revisions.Count);
            Assert.Equal(1, revisions[0].RevisionNumber);
            Assert.Equal("Billing Flow", revisions[0].Name);
            Assert.Single(revisions[0].Steps);
            Assert.Equal("10", revisions[0].Steps[0].Parameters["seconds"]);
            Assert.Equal(2, revisions[1].RevisionNumber);
            Assert.Equal("Billing Flow Updated", revisions[1].Name);
            Assert.Equal(2, revisions[1].Steps.Count);
            Assert.Equal("POST", revisions[1].Steps[1].Parameters["method"]);
        }
    }

    /// <summary>
    /// Ensures workflow listing returns all workflows ordered by most recently updated first.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ListAsync_ReturnsWorkflowsOrderedByUpdatedAtDescending()
    {
        var t1 = new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(5);

        await using (var context = CreateDbContext())
        {
            await new SqliteDatabaseInitializer(context).InitializeAsync();
            var repository = new EfWorkflowRepository(context);

            await repository.AddAsync(WorkflowDefinition.Create(
                "Older Flow",
                null,
                [new WorkflowStep("step-1", "delay", "Wait")],
                t1));

            await repository.AddAsync(WorkflowDefinition.Create(
                "Newer Flow",
                null,
                [new WorkflowStep("step-1", "delay", "Wait")],
                t2));
        }

        await using (var verifyContext = CreateDbContext())
        {
            var repository = new EfWorkflowRepository(verifyContext);
            var workflows = await repository.ListAsync();

            Assert.Equal(2, workflows.Count);
            Assert.Equal("Newer Flow", workflows[0].Name);
            Assert.Equal("Older Flow", workflows[1].Name);
        }
    }

    /// <summary>
    /// Ensures the database uniqueness constraint rejects duplicate normalized workflow names.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task AddAsync_DuplicateNormalizedName_ThrowsWorkflowConflictException()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

        await using var context = CreateDbContext();
        await new SqliteDatabaseInitializer(context).InitializeAsync();
        var repository = new EfWorkflowRepository(context);

        var first = WorkflowDefinition.Create(
            "Unique Workflow",
            null,
            [new WorkflowStep("step-1", "delay", "Wait")],
            now);

        var duplicate = WorkflowDefinition.Create(
            "unique workflow",
            null,
            [new WorkflowStep("step-1", "delay", "Wait")],
            now);

        await repository.AddAsync(first);

        await Assert.ThrowsAsync<WorkflowConflictException>(() => repository.AddAsync(duplicate));
    }

    /// <summary>
    /// Ensures the composite uniqueness index rejects duplicate revision numbers for the same workflow.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task AddRevisionAsync_DuplicateRevisionNumber_ThrowsWorkflowConflictException()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

        await using var context = CreateDbContext();
        await new SqliteDatabaseInitializer(context).InitializeAsync();
        var repository = new EfWorkflowRepository(context);

        var workflow = WorkflowDefinition.Create(
            "Revision Constraint Flow",
            null,
            [new WorkflowStep("step-1", "delay", "Wait")],
            now);

        await repository.AddAsync(workflow);

        var duplicateRevision = WorkflowRevision.Rehydrate(
            WorkflowRevisionId.New(),
            workflow.Id,
            1,
            workflow.Name,
            workflow.Description,
            [new WorkflowStep("step-1", "delay", "Duplicate rev 1")],
            now.AddMinutes(1));

        await Assert.ThrowsAsync<WorkflowConflictException>(
            () => repository.AddRevisionAsync(workflow, duplicateRevision));
    }

    /// <summary>
    /// Releases SQLite connection pools and removes the temporary database file.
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
    /// Creates a fresh <see cref="AutoMauiDbContext"/> targeting the isolated temporary SQLite file.
    /// </summary>
    /// <returns>A configured <see cref="AutoMauiDbContext"/> instance.</returns>
    private AutoMauiDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AutoMauiDbContext>()
            .UseSqlite($"Data Source={_databasePath}")
            .Options;

        return new AutoMauiDbContext(options);
    }
}
