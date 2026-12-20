using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Services;

/// <summary>
/// Native .NET MAUI <see cref="ISecretPreferences"/> implementation backed by <see cref="SecureStorage.Default"/>
/// via <see cref="MauiSecureSecretStore"/>. Never persists credentials in <c>Preferences</c> or plaintext files.
/// </summary>
public sealed class MauiSecretPreferences(
    ISecretStore secretStore,
    ISecretsApiClient secretsApiClient)
    : SecretPreferencesBase(secretStore, secretsApiClient, "MAUI SecureStorage (OS keychain / Credential Locker / KeyStore)")
{
    /// <inheritdoc />
    public override bool SupportsPersistentLocalStorage => true;
}
