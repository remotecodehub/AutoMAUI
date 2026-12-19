namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// In-memory implementation of <see cref="ISetupProgressStore"/> for tests and stateless hosts.
/// </summary>
public sealed class InMemorySetupProgressStore : ISetupProgressStore
{
    /// <summary>Current in-memory setup progress snapshot.</summary>
    private SetupWizardProgress _progress = new();

    /// <inheritdoc />
    public Task<SetupWizardProgress> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_progress);

    /// <inheritdoc />
    public Task SaveAsync(SetupWizardProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        progress.UpdatedAtUtc = DateTimeOffset.UtcNow;
        _progress = progress;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken = default)
    {
        _progress = new SetupWizardProgress();
        return Task.CompletedTask;
    }
}
