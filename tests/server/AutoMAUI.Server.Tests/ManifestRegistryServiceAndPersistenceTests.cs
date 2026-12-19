using System.Text.Json.Nodes;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Infrastructure.Manifests;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Application and SQLite persistence integration tests for the Stage 08 custom action manifest registry:
/// registration, immutable version history, pagination/filtering, optimistic concurrency, ownership isolation,
/// lifecycle audit trail, and cancellation.
/// </summary>
public sealed class ManifestRegistryServiceAndPersistenceTests : IAsyncDisposable
{
    /// <summary>
    /// Isolated SQLite database file path for this test instance.
    /// </summary>
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"automaui-manifest-db-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Verifies registration, version-aware immutable updates, version retrieval, deactivation, removal,
    /// audit history preservation, and data consistency after reopening the database context.
    /// </summary>
    [Fact]
    public async Task RegistryLifecycle_PersistsImmutableVersionsAndAuditTrailAcrossContextReopen()
    {
        await InitializeDatabaseAsync();

        var owner = new MutableOwnerContext("tenant-alpha", "alice");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero));
        var v1Raw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");

        await using (var db = CreateDbContext())
        {
            var service = CreateService(db, owner, time);

            // Validate without registering does not persist.
            var validateOnly = await service.ValidateAsync(new ValidateManifestCommand(v1Raw));
            Assert.True(validateOnly.Validation.IsValid);
            Assert.Empty((await service.ListAsync(new ListManifestsQuery())).Items);

            // Register v1.0.0.
            var created = await service.RegisterAsync(new RegisterManifestCommand(v1Raw));
            Assert.True(created.IsSuccess);
            Assert.Equal("remotecodehub.actions.http-probe", created.Value!.ManifestId);
            Assert.Equal("1.0.0", created.Value.CurrentVersion);
            Assert.Equal(ManifestLifecycleStatus.Active, created.Value.Status);

            // Duplicate registration rejected with Conflict.
            var duplicate = await service.RegisterAsync(new RegisterManifestCommand(v1Raw));
            Assert.False(duplicate.IsSuccess);
            Assert.Equal(ApplicationErrorKind.Conflict, duplicate.ErrorKind);

            // Update to v1.1.0 creates a second immutable version.
            time.Advance(TimeSpan.FromMinutes(10));
            var v11Json = JsonNode.Parse(v1Raw)!.AsObject();
            v11Json["version"] = "1.1.0";
            v11Json["displayName"] = "HTTP Health Probe Pack v1.1";
            var updated = await service.UpdateAsync(new UpdateManifestCommand(
                "remotecodehub.actions.http-probe",
                v11Json.ToJsonString(),
                ExpectedConcurrencyVersion: 1));
            Assert.True(updated.IsSuccess);
            Assert.Equal("1.1.0", updated.Value!.CurrentVersion);
            Assert.Equal(2, updated.Value.ConcurrencyVersion);

            // Stale concurrency token rejected with Conflict.
            var v12Json = JsonNode.Parse(v1Raw)!.AsObject();
            v12Json["version"] = "1.2.0";
            var stale = await service.UpdateAsync(new UpdateManifestCommand(
                "remotecodehub.actions.http-probe",
                v12Json.ToJsonString(),
                ExpectedConcurrencyVersion: 1));
            Assert.False(stale.IsSuccess);
            Assert.Equal(ApplicationErrorKind.Conflict, stale.ErrorKind);

            // Deactivate and then remove.
            time.Advance(TimeSpan.FromMinutes(5));
            var deactivated = await service.DeactivateAsync("remotecodehub.actions.http-probe", expectedConcurrencyVersion: 2);
            Assert.True(deactivated.IsSuccess);
            Assert.Equal(ManifestLifecycleStatus.Deactivated, deactivated.Value!.Status);

            time.Advance(TimeSpan.FromMinutes(5));
            var removed = await service.RemoveAsync("remotecodehub.actions.http-probe", expectedConcurrencyVersion: 3);
            Assert.True(removed.IsSuccess);
            Assert.Equal(ManifestLifecycleStatus.Removed, removed.Value!.Status);
        }

        // Reopen fresh DbContext to verify full persistence, immutable v1.0.0 JSON, and 4 audit records.
        await using (var reopenedDb = CreateDbContext())
        {
            var repo = new EfManifestRegistryRepository(reopenedDb);
            var service = CreateService(reopenedDb, owner, time);

            // Hidden from default GET and List when removed.
            var defaultGet = await service.GetByIdAsync("remotecodehub.actions.http-probe");
            Assert.Equal(ApplicationErrorKind.NotFound, defaultGet.ErrorKind);

            // Still accessible with includeRemoved=true; both immutable versions preserved verbatim.
            var versions = await service.GetVersionsAsync("remotecodehub.actions.http-probe", includeRemoved: true);
            Assert.True(versions.IsSuccess);
            Assert.Equal(["1.0.0", "1.1.0"], versions.Value!.Select(v => v.Version).ToArray());

            var v1Stored = await service.GetVersionAsync("remotecodehub.actions.http-probe", "1.0.0", includeRemoved: true);
            Assert.True(v1Stored.IsSuccess);
            Assert.Equal(v1Raw, v1Stored.Value!.RawManifestJson);

            var audit = await repo.GetAuditHistoryAsync("remotecodehub.actions.http-probe", "tenant-alpha");
            Assert.Equal(["Registered", "VersionAdded", "Deactivated", "Removed"], audit.Select(a => a.Action).ToArray());
        }
    }

    /// <summary>
    /// Verifies ownership/tenant isolation, pagination, and filtering by status, integrationFamily, distributionType, and search.
    /// </summary>
    [Fact]
    public async Task ListAndOwnership_EnforcesTenantIsolationPaginationAndFiltering()
    {
        await InitializeDatabaseAsync();

        var owner = new MutableOwnerContext("tenant-a", "alice");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 14, 0, 0, TimeSpan.Zero));

        await using var db = CreateDbContext();
        var service = CreateService(db, owner, time);

        // Register 3 manifests in tenant-a.
        Assert.True((await service.RegisterAsync(new RegisterManifestCommand(
            ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json")))).IsSuccess);

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await service.RegisterAsync(new RegisterManifestCommand(
            ManifestValidationTests.LoadFixture("appium-windows-desktop.manifest.json")))).IsSuccess);

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await service.RegisterAsync(new RegisterManifestCommand(
            ManifestValidationTests.LoadFixture("dnx-tool-mcp-stdio.manifest.json")))).IsSuccess);

        // Switch to tenant-b: tenant-a manifests are invisible, and tenant-b can register the same manifestId independently.
        owner.OwnerScope = "tenant-b";
        Assert.Equal(0, (await service.ListAsync(new ListManifestsQuery())).TotalCount);
        Assert.True((await service.RegisterAsync(new RegisterManifestCommand(
            ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json")))).IsSuccess);

        // Switch back to tenant-a and test filtering + pagination.
        owner.OwnerScope = "tenant-a";
        var page1 = await service.ListAsync(new ListManifestsQuery(Page: 1, PageSize: 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);

        var page2 = await service.ListAsync(new ListManifestsQuery(Page: 2, PageSize: 2));
        Assert.Equal(3, page2.TotalCount);
        Assert.Single(page2.Items);

        var byFamily = await service.ListAsync(new ListManifestsQuery(IntegrationFamily: "appium-windows-desktop"));
        Assert.Single(byFamily.Items);
        Assert.Equal("remotecodehub.actions.appium-windows-desktop", byFamily.Items[0].ManifestId);

        var byDist = await service.ListAsync(new ListManifestsQuery(DistributionType: "dnx-tool"));
        Assert.Single(byDist.Items);

        var bySearch = await service.ListAsync(new ListManifestsQuery(Search: "Health Probe"));
        Assert.Single(bySearch.Items);
        Assert.Equal("remotecodehub.actions.http-probe", bySearch.Items[0].ManifestId);
    }

    /// <summary>
    /// Verifies cancellation token propagation aborts persistence operations cleanly.
    /// </summary>
    [Fact]
    public async Task RegisterAsync_HonorsCancellationToken()
    {
        await InitializeDatabaseAsync();

        await using var db = CreateDbContext();
        var service = CreateService(db, new MutableOwnerContext("default", "tester"), TimeProvider.System);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.RegisterAsync(new RegisterManifestCommand(
                ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json")),
                cts.Token));
    }

    /// <summary>
    /// Applies EF Core migrations to the isolated SQLite test database.
    /// </summary>
    private async Task InitializeDatabaseAsync()
    {
        await using var db = CreateDbContext();
        var initializer = new SqliteDatabaseInitializer(db);
        await initializer.InitializeAsync();
    }

    /// <summary>
    /// Creates an <see cref="AutoMauiDbContext"/> pointing at the isolated SQLite file.
    /// </summary>
    private AutoMauiDbContext CreateDbContext()
    {
        var opts = new DbContextOptionsBuilder<AutoMauiDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;
        return new AutoMauiDbContext(opts);
    }

    /// <summary>
    /// Constructs a <see cref="ManifestRegistryService"/> wired to SQLite and the canonical embedded schema.
    /// </summary>
    private static ManifestRegistryService CreateService(
        AutoMauiDbContext db,
        IManifestOwnerContext ownerContext,
        TimeProvider timeProvider)
    {
        var options = Options.Create(new ManifestRegistryOptions
        {
            EnableRemoteSchemaFetch = false,
            ServerVersion = "0.4.0",
            ServerApiVersion = "v1"
        });

        var schemaProvider = new CachingManifestSchemaProvider(
            options,
            new DummyHttpClientFactory(),
            timeProvider,
            NullLogger<CachingManifestSchemaProvider>.Instance);

        var validator = new PublicContractManifestValidator(schemaProvider, options);
        var repo = new EfManifestRegistryRepository(db);
        var policy = new DeclarativeOnlyCustomActionExecutionPolicy();

        return new ManifestRegistryService(repo, validator, ownerContext, policy, timeProvider);
    }

    /// <summary>
    /// Cleans up the isolated SQLite file.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _dbPath, $"{_dbPath}-wal", $"{_dbPath}-shm" })
        {
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch (IOException) { }
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Mutable test owner context for verifying tenant isolation.
    /// </summary>
    private sealed class MutableOwnerContext(string ownerScope, string actor) : IManifestOwnerContext
    {
        /// <summary>
        /// Gets or sets the active owner scope.
        /// </summary>
        public string OwnerScope { get; set; } = ownerScope;

        /// <summary>
        /// Gets or sets the active actor.
        /// </summary>
        public string Actor { get; set; } = actor;

        /// <summary>
        /// Returns the active owner scope.
        /// </summary>
        public string GetCurrentOwnerScope() => OwnerScope;

        /// <summary>
        /// Returns the active actor.
        /// </summary>
        public string GetCurrentActor() => Actor;
    }

    /// <summary>
    /// Offline dummy HTTP client factory ensuring tests never touch the network.
    /// </summary>
    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        /// <summary>
        /// Throws if any remote HTTP call is attempted.
        /// </summary>
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Offline test must not make HTTP calls.");
    }
}
