using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AutoMAUI.Server.Infrastructure.Identity;

/// <summary>
/// Generates signed HMAC-SHA256 JWT Bearer access tokens containing user identity, roles, and effective permissions.
/// Never embeds passwords, API keys, or external provider secrets in JWT claims.
/// </summary>
/// <param name="jwtOptions">Configured JWT signing and lifetime options.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class JwtTokenGenerator(
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Creates a signed JWT Bearer token for the authenticated user.
    /// </summary>
    public AuthTokenResult Generate(
        ApplicationUser user,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(permissions);

        var opts = jwtOptions.Value;
        var keyBytes = ResolveSigningKeyBytes(opts.SigningKey);
        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT_KEY is missing or shorter than 256 bits (32 bytes). Configure a cryptographically strong JWT_KEY.");
        }

        var now = timeProvider.GetUtcNow();
        var expires = now.AddMinutes(opts.AccessTokenExpirationMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new("must_change_password", user.MustChangePassword ? "true" : "false")
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
        {
            claims.Add(new Claim(AutoMauiPermissions.ClaimType, permission));
        }

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: opts.Issuer,
            audience: opts.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);

        return new AuthTokenResult(
            serialized,
            "Bearer",
            expires,
            user.Id,
            user.Email ?? string.Empty,
            roles,
            permissions,
            user.MustChangePassword);
    }

    /// <summary>
    /// Resolves raw signing key bytes from either Base64 or UTF-8 string format.
    /// </summary>
    internal static byte[] ResolveSigningKeyBytes(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return [];
        }

        var trimmed = rawKey.Trim();
        try
        {
            var decoded = Convert.FromBase64String(trimmed);
            if (decoded.Length >= 32)
            {
                return decoded;
            }
        }
        catch (FormatException)
        {
            // Fall through to UTF-8 encoding for non-Base64 high-entropy secrets.
        }

        return Encoding.UTF8.GetBytes(trimmed);
    }
}
