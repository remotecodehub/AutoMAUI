using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Cli.Services;

/// <summary>
/// Console CLI <see cref="ISecretPreferences"/> implementation backed by <see cref="ConsoleOsSecretStore"/>
/// (Windows DPAPI CurrentUser on Windows; <c>0600</c> encrypted storage on Linux/macOS).
/// </summary>
public sealed class ConsoleSecretPreferences(
    ISecretStore secretStore,
    ISecretsApiClient secretsApiClient)
    : SecretPreferencesBase(
        secretStore,
        secretsApiClient,
        OperatingSystem.IsWindows()
            ? "Windows DPAPI (CurrentUser OS-backed encryption)"
            : "OS user-restricted encrypted storage (0600 AES-256-GCM)")
{
    /// <inheritdoc />
    public override bool SupportsPersistentLocalStorage => true;
}
