using System.Net;
using System.Net.Http.Headers;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Outgoing HTTP delegating handler that attaches the active JWT Bearer token (or scoped API key)
/// from <see cref="IAuthSessionService"/> to AutoMAUI Server requests, detects expired sessions on HTTP 401,
/// and notifies <see cref="IAuthUiCoordinator"/> without logging out the user on HTTP 403 Forbidden.
/// </summary>
/// <param name="authSession">The shared client authentication session service.</param>
/// <param name="authUiCoordinator">Optional global UI coordinator notified on HTTP 401 responses.</param>
public sealed class AuthenticatedServerHttpHandler(
    IAuthSessionService authSession,
    IAuthUiCoordinator? authUiCoordinator = null) : DelegatingHandler
{
    /// <summary>HTTP header name carrying scoped AutoMAUI API keys.</summary>
    public const string ApiKeyHeaderName = "X-Api-Key";

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var attachedBearer = false;

        if (request.Headers.Authorization is null)
        {
            var token = authSession.GetAccessToken();
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                attachedBearer = true;
            }
            else if (!request.Headers.Contains(ApiKeyHeaderName))
            {
                var apiKey = authSession.GetApiKey();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    request.Headers.TryAddWithoutValidation(ApiKeyHeaderName, apiKey);
                }
            }
        }

        var response = await base.SendAsync(request, cancellationToken);

        // HTTP 401 Unauthorized invalidates an expired/rejected interactive JWT and triggers the single login dialog.
        // HTTP 403 Forbidden (insufficient permissions) intentionally leaves the authenticated session intact.
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            var requestPath = request.RequestUri?.AbsolutePath;
            if (attachedBearer)
            {
                await authSession.MarkSessionExpiredAsync(cancellationToken);
            }

            if (!AuthUiCoordinator.IsAuthEndpointPath(requestPath))
            {
                authUiCoordinator?.NotifyUnauthorized(requestPath);
            }
        }

        return response;
    }
}
