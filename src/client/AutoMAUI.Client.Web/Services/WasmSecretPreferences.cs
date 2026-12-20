using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Web.Services;

/// <summary>
/// Blazor WebAssembly <see cref="ISecretPreferences"/> implementation keeping temporary credentials strictly in memory.
/// Never writes secrets to browser <c>localStorage</c> or <c>sessionStorage</c>, submits directly over HTTPS to the
/// authenticated Server API, and clears temporary values immediately after submission or cancellation.
/// </summary>
public sealed class WasmSecretPreferences(
    ISecretStore secretStore,
    ISecretsApiClient secretsApiClient)
    : SecretPreferencesBase(
        secretStore,
        secretsApiClient,
        "Browser memory only (never persisted to localStorage/sessionStorage; cleared after submit or cancel)")
{
    /// <inheritdoc />
    public override bool SupportsPersistentLocalStorage => false;
}
