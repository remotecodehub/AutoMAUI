using System.Net;
using System.Net.Http.Headers;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Outgoing HTTP delegating handler that attaches the active JWT Bearer token (or scoped API key)
/// from <see cref="IAuthSessionService"/> to AutoMAUI Server requests and detects expired sessions on HTTP 401.
/// </summary>
/// <param name="authSession">The shared client authentication session service.</param>
public sealed class AuthenticatedServerHttpHandler(IAuthSessionService authSession) : DelegatingHandler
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

        if (response.StatusCode == HttpStatusCode.Unauthorized && attachedBearer)
        {
            await authSession.MarkSessionExpiredAsync(cancellationToken);
        }

        return response;
    }
}
