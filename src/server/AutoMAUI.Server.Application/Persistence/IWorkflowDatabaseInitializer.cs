namespace AutoMAUI.Server.Application.Persistence;

/// <summary>
/// Application-owned port for explicitly initializing and migrating the server database safely.
/// </summary>
public interface IWorkflowDatabaseInitializer
{
    /// <summary>
    /// Applies pending non-destructive schema migrations so the database is ready for use.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels database initialization.</param>
    /// <returns>A task representing the asynchronous initialization operation.</returns>
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
