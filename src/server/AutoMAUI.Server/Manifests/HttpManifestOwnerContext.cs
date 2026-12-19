using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP host implementation of <see cref="IManifestOwnerContext"/> supplying ownership/tenant isolation
/// from the authenticated principal when available, or a bounded explicit scope header/default scope
/// until Stage 11 authentication is introduced.
/// </summary>
/// <param name="httpContextAccessor">Accessor for the active HTTP request context.</param>
/// <param name="options">Configured manifest registry options.</param>
internal sealed partial class HttpManifestOwnerContext(
    IHttpContextAccessor httpContextAccessor,
    IOptions<ManifestRegistryOptions> options) : IManifestOwnerContext
{
    /// <summary>
    /// Optional HTTP request header carrying an explicit owner/tenant scope when unauthenticated.
    /// </summary>
    internal const string OwnerScopeHeaderName = "X-AutoMaui-Owner";

    /// <summary>
    /// Optional HTTP request header carrying a safe actor identifier for audit logs.
    /// </summary>
    internal const string ActorHeaderName = "X-AutoMaui-Actor";

    /// <summary>
    /// Resolves the normalized ownership/tenant scope for the current HTTP request.
    /// </summary>
    /// <returns>The normalized owner scope identifier.</returns>
    public string GetCurrentOwnerScope()
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext?.User?.Identity?.IsAuthenticated == true &&
            !string.IsNullOrWhiteSpace(httpContext.User.Identity.Name))
        {
            return CustomActionManifestRegistration.NormalizeOwnerScope(httpContext.User.Identity.Name);
        }

        if (httpContext is not null &&
            httpContext.Request.Headers.TryGetValue(OwnerScopeHeaderName, out var headerValues))
        {
            var candidate = headerValues.FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(candidate) && SafeScopeRegex().IsMatch(candidate))
            {
                return CustomActionManifestRegistration.NormalizeOwnerScope(candidate);
            }
        }

        return CustomActionManifestRegistration.NormalizeOwnerScope(options.Value.DefaultOwnerScope);
    }

    /// <summary>
    /// Resolves a safe actor identifier for audit logging.
    /// </summary>
    /// <returns>The actor identifier.</returns>
    public string GetCurrentActor()
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext?.User?.Identity?.IsAuthenticated == true &&
            !string.IsNullOrWhiteSpace(httpContext.User.Identity.Name))
        {
            return httpContext.User.Identity.Name.Trim();
        }

        if (httpContext is not null &&
            httpContext.Request.Headers.TryGetValue(ActorHeaderName, out var headerValues))
        {
            var candidate = headerValues.FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(candidate) && SafeScopeRegex().IsMatch(candidate))
            {
                return candidate;
            }
        }

        return "anonymous";
    }

    /// <summary>
    /// Compiled regular expression matching safe owner scope and actor header values.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex SafeScopeRegex();
}
