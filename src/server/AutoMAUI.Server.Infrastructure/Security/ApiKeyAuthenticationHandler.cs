using System.Security.Claims;
using System.Text.Encodings.Web;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Dedicated ASP.NET Core authentication handler validating scoped API keys presented in the <c>X-Api-Key</c> header.
/// Completely separated from JWT Bearer authentication and emits only the explicit scopes bound to the key.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyService apiKeyService)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>
    /// Authentication scheme name for API key authentication.
    /// </summary>
    public const string SchemeName = "ApiKey";

    /// <summary>
    /// HTTP header carrying the plaintext API key.
    /// </summary>
    public const string HeaderName = "X-Api-Key";

    /// <summary>
    /// Authenticates incoming requests carrying <c>X-Api-Key</c>.
    /// </summary>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var headerValues))
        {
            return AuthenticateResult.NoResult();
        }

        var presentedKey = headerValues.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(presentedKey))
        {
            return AuthenticateResult.Fail("Empty X-Api-Key header.");
        }

        var validation = await apiKeyService.ValidateAsync(presentedKey, Context.RequestAborted);
        if (!validation.IsValid || validation.ApiKeyId is null || string.IsNullOrWhiteSpace(validation.OwnerUserId))
        {
            return AuthenticateResult.Fail(validation.FailureReason ?? "Invalid API key.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, validation.OwnerUserId),
            new("auth_scheme", SchemeName),
            new("api_key_id", validation.ApiKeyId.Value.ToString("D")),
            new("api_key_name", validation.KeyName ?? string.Empty)
        };

        if (validation.Scopes is not null)
        {
            foreach (var scope in validation.Scopes)
            {
                claims.Add(new Claim(AutoMauiPermissions.ClaimType, scope));
            }
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }
}
