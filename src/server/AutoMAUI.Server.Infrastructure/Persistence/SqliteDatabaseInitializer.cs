using AutoMAUI.Server.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Applies non-destructive EF Core migrations to initialize the SQLite database.
/// </summary>
/// <param name="dbContext">The database context targeting the configured SQLite database.</param>
internal sealed class SqliteDatabaseInitializer(AutoMauiDbContext dbContext) : IWorkflowDatabaseInitializer
{
    /// <summary>
    /// Applies pending EF Core migrations without deleting or recreating existing data.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels database migration.</param>
    /// <returns>A task representing the asynchronous migration operation.</returns>
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        return dbContext.Database.MigrateAsync(cancellationToken);
    }
}
