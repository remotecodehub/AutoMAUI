namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Persists strictly non-sensitive <see cref="SetupWizardProgress"/> across application sessions.
/// </summary>
public interface ISetupProgressStore
{
    /// <summary>Loads the persisted non-sensitive setup progress, or default progress if none exists.</summary>
    Task<SetupWizardProgress> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves non-sensitive setup progress.</summary>
    Task SaveAsync(SetupWizardProgress progress, CancellationToken cancellationToken = default);

    /// <summary>Clears persisted setup progress.</summary>
    Task ResetAsync(CancellationToken cancellationToken = default);
}
