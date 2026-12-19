using System.Text.Json;
using AutoMAUI.Client.Core.Api.Serialization;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Services;

/// <summary>
/// Persists strictly non-sensitive <see cref="SetupWizardProgress"/> in MAUI <see cref="Preferences.Default"/>.
/// Secrets are never stored in preferences.
/// </summary>
public sealed class MauiPreferencesSetupProgressStore : ISetupProgressStore
{
    /// <summary>Preference key storing serialized non-sensitive setup wizard progress.</summary>
    private const string PreferenceKey = "automaui.setup.progress.v1";

    /// <inheritdoc />
    public Task<SetupWizardProgress> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var raw = Preferences.Default.Get<string?>(PreferenceKey, null);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Task.FromResult(new SetupWizardProgress());
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<SetupWizardProgress>(raw, ServerApiJson.DefaultOptions);
            return Task.FromResult(parsed ?? new SetupWizardProgress());
        }
        catch (JsonException)
        {
            return Task.FromResult(new SetupWizardProgress());
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(SetupWizardProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var json = JsonSerializer.Serialize(progress, ServerApiJson.DefaultOptions);
        Preferences.Default.Set(PreferenceKey, json);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Preferences.Default.Remove(PreferenceKey);
        return Task.CompletedTask;
    }
}
