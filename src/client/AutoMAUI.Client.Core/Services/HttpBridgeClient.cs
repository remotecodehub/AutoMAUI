using System.Net.Http.Json;
using System.Text.Json;
using AutoMAUI.Client.Core.Api.Serialization;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// HTTP implementation of <see cref="IBridgeClient"/> enforcing loopback-only endpoints and session token headers.
/// </summary>
/// <param name="httpClient">The injected HTTP client used to probe the local CLI bridge.</param>
/// <param name="hostCapabilities">Host capability descriptor.</param>
public sealed class HttpBridgeClient(
    HttpClient httpClient,
    IClientHostCapabilities hostCapabilities) : IBridgeClient
{
    /// <summary>HTTP header carrying the local CLI bridge session pairing token.</summary>
    public const string SessionTokenHeaderName = "X-AutoMAUI-Bridge-Token";

    /// <summary>In-memory session token (never persisted to browser local storage).</summary>
    private string? _sessionToken;

    /// <summary>Backing field for <see cref="CurrentSnapshot"/>.</summary>
    private BridgeStatusSnapshot _snapshot = CreateInitialSnapshot(hostCapabilities);

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public BridgeStatusSnapshot CurrentSnapshot => _snapshot;

    /// <inheritdoc />
    public async Task<BridgeStatusSnapshot> ConnectAsync(
        string bridgeEndpoint,
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (!hostCapabilities.SupportsLocalCliBridgeClient)
        {
            var unsupported = new BridgeStatusSnapshot(
                BridgeConnectionState.NotInstalled,
                null,
                null,
                "Local CLI bridge mode is only used by the browser WebAssembly host.",
                DateTimeOffset.UtcNow);
            Update(unsupported);
            return unsupported;
        }

        if (!Uri.TryCreate(bridgeEndpoint?.Trim(), UriKind.Absolute, out var uri) ||
            !uri.IsLoopback ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            var invalid = new BridgeStatusSnapshot(
                BridgeConnectionState.Error,
                bridgeEndpoint,
                null,
                "Bridge endpoint must be a local loopback HTTP address (http://127.0.0.1:<port>/ or http://[::1]:<port>/).",
                DateTimeOffset.UtcNow);
            Update(invalid);
            return invalid;
        }

        if (string.IsNullOrWhiteSpace(sessionToken))
        {
            var missingToken = new BridgeStatusSnapshot(
                BridgeConnectionState.Error,
                uri.AbsoluteUri,
                null,
                "A session pairing token from the local CLI bridge is required.",
                DateTimeOffset.UtcNow);
            Update(missingToken);
            return missingToken;
        }

        _sessionToken = sessionToken.Trim();
        Update(new BridgeStatusSnapshot(
            BridgeConnectionState.Connecting,
            uri.AbsoluteUri,
            null,
            "Connecting to local CLI bridge...",
            DateTimeOffset.UtcNow));

        try
        {
            var statusUri = new Uri(uri, "bridge/status");
            using var request = new HttpRequestMessage(HttpMethod.Get, statusUri);
            request.Headers.TryAddWithoutValidation(SessionTokenHeaderName, _sessionToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            using var response = await httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var err = new BridgeStatusSnapshot(
                    BridgeConnectionState.Error,
                    uri.AbsoluteUri,
                    null,
                    response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                        ? "Bridge session token was rejected. Verify the token printed by AutoMAUI.Client.Cli."
                        : $"Local CLI bridge returned HTTP {(int)response.StatusCode}.",
                    DateTimeOffset.UtcNow);
                Update(err);
                return err;
            }

            var payload = await response.Content.ReadFromJsonAsync<BridgeStatusPayload>(
                ServerApiJson.DefaultOptions,
                timeoutCts.Token);

            var connected = new BridgeStatusSnapshot(
                BridgeConnectionState.Connected,
                uri.AbsoluteUri,
                payload?.ServerEndpoint,
                "Connected to local AutoMAUI CLI bridge.",
                DateTimeOffset.UtcNow);
            Update(connected);
            return connected;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var timeout = new BridgeStatusSnapshot(
                BridgeConnectionState.Unavailable,
                uri.AbsoluteUri,
                null,
                "Timed out connecting to local CLI bridge. Ensure AutoMAUI.Client.Cli --bridge is running.",
                DateTimeOffset.UtcNow);
            Update(timeout);
            return timeout;
        }
        catch (HttpRequestException)
        {
            var unavailable = new BridgeStatusSnapshot(
                BridgeConnectionState.Unavailable,
                uri.AbsoluteUri,
                null,
                "Local CLI bridge is not reachable. Start AutoMAUI.Client.Cli --bridge <server-url> on your desktop host.",
                DateTimeOffset.UtcNow);
            Update(unavailable);
            return unavailable;
        }
        catch (JsonException)
        {
            var malformed = new BridgeStatusSnapshot(
                BridgeConnectionState.Error,
                uri.AbsoluteUri,
                null,
                "Local CLI bridge returned an unexpected status payload.",
                DateTimeOffset.UtcNow);
            Update(malformed);
            return malformed;
        }
    }

    /// <inheritdoc />
    public void Disconnect()
    {
        _sessionToken = null;
        Update(CreateInitialSnapshot(hostCapabilities));
    }

    /// <summary>Creates the initial snapshot based on host capabilities.</summary>
    private static BridgeStatusSnapshot CreateInitialSnapshot(IClientHostCapabilities capabilities) =>
        capabilities.SupportsLocalCliBridgeClient
            ? new BridgeStatusSnapshot(
                BridgeConnectionState.NotRunning,
                null,
                null,
                "Local CLI bridge is not connected. Non-bridge features remain available.")
            : new BridgeStatusSnapshot(
                BridgeConnectionState.NotInstalled,
                null,
                null,
                "Native host connects directly without a browser bridge.");

    /// <summary>Updates the current snapshot and notifies listeners.</summary>
    private void Update(BridgeStatusSnapshot snapshot)
    {
        _snapshot = snapshot;
        Changed?.Invoke();
    }

    /// <summary>Internal payload returned by <c>GET /bridge/status</c>.</summary>
    private sealed record BridgeStatusPayload(string? Status, string? ServerEndpoint);
}
