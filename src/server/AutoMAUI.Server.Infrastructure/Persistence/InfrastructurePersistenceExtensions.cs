using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Workflows.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Registers Infrastructure persistence services without exposing EF Core types to outer layers.
/// </summary>
public static class InfrastructurePersistenceExtensions
{
    /// <summary>
    /// Registers the SQLite database context, workflow repository, and database initializer.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddDbContext<AutoMauiDbContext>(static (serviceProvider, options) =>
        {
            var databaseOptions = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseSqlite(
                databaseOptions.ConnectionString,
                static sqliteOptions => sqliteOptions.MigrationsAssembly(typeof(AutoMauiDbContext).Assembly.FullName));
        });

        services.AddScoped<IWorkflowRepository, EfWorkflowRepository>();
        services.AddScoped<IWorkflowDatabaseInitializer, SqliteDatabaseInitializer>();

        return services;
    }
}
