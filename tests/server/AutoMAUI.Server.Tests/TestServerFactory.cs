using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Provides an in-memory ASP.NET Core test host for <see cref="Program"/> backed by an isolated temporary SQLite database.
/// </summary>
/// <param name="environmentName">The hosting environment name to run under.</param>
/// <param name="configurationOverrides">Optional in-memory configuration overrides.</param>
public sealed class TestServerFactory(
    string environmentName = "Production",
    IReadOnlyDictionary<string, string?>? configurationOverrides = null) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Isolated temporary SQLite file path allocated for this factory instance.
    /// </summary>
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"automaui-server-test-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Configures the web host environment, isolated SQLite connection string, and optional configuration overrides for tests.
    /// </summary>
    /// <param name="builder">The web host builder to configure.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);

        builder.ConfigureServices(static services =>
        {
            services.AddControllers().AddApplicationPart(typeof(TestFaultController).Assembly);
        });

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var defaults = new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                ["Database:AutoMigrateOnStartup"] = "true"
            };

            configBuilder.AddInMemoryCollection(defaults);

            if (configurationOverrides is not null)
            {
                configBuilder.AddInMemoryCollection(configurationOverrides);
            }
        });
    }

    /// <summary>
    /// Disposes the test host and deletes the isolated temporary SQLite database file.
    /// </summary>
    /// <returns>A task representing asynchronous disposal.</returns>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
        DeleteIfExists(_databasePath);
        DeleteIfExists($"{_databasePath}-wal");
        DeleteIfExists($"{_databasePath}-shm");
    }

    /// <summary>
    /// Deletes a temporary file if it exists, ignoring transient file lock cleanup issues.
    /// </summary>
    /// <param name="path">The file path to remove.</param>
    private static void DeleteIfExists(string path)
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
