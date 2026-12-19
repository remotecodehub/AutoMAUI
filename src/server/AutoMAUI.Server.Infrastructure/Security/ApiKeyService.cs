using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Manages scoped, SHA-256 hashed API keys with one-time creation disclosure, expiration, revocation, and audit logging.
/// </summary>
/// <param name="dbContext">AutoMAUI database context.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class ApiKeyService(
    AutoMauiDbContext dbContext,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider) : IApiKeyService
{
    /// <summary>
    /// Key prefix identifying AutoMAUI API keys.
    /// </summary>
    private const string KeyPrefixToken = "amk_";

    /// <summary>
    /// Creates a new scoped API key, persisting only its SHA-256 hash and returning the plaintext key once.
    /// </summary>
    public async Task<ApplicationResult<ApiKeyCreationResult>> CreateAsync(
        string ownerUserId,
        IReadOnlyCollection<string> ownerPermissions,
        string name,
        IReadOnlyList<string> scopes,
        DateTimeOffset? expiresAtUtc,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<WorkflowValidationError>();

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 128)
        {
            errors.Add(new WorkflowValidationError("API_KEY_NAME_INVALID", "name", "API key name is required and must be at most 128 characters."));
        }

        if (scopes is null || scopes.Count == 0)
        {
            errors.Add(new WorkflowValidationError("API_KEY_SCOPES_REQUIRED", "scopes", "At least one permission scope must be granted to an API key."));
        }

        var now = timeProvider.GetUtcNow();
        if (expiresAtUtc.HasValue && expiresAtUtc.Value <= now)
        {
            errors.Add(new WorkflowValidationError("API_KEY_EXPIRATION_INVALID", "expiresAtUtc", "API key expiration must be in the future."));
        }

        var normalizedScopes = (scopes ?? [])
            .Where(static s => !string.IsNullOrWhiteSpace(s))
            .Select(static s => s.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var scope in normalizedScopes)
        {
            if (!AutoMauiPermissions.All.Contains(scope, StringComparer.Ordinal))
            {
                errors.Add(new WorkflowValidationError("API_KEY_SCOPE_UNKNOWN", "scopes", $"Unknown permission scope '{scope}'."));
            }
            else if (!ownerPermissions.Contains(scope, StringComparer.Ordinal))
            {
                errors.Add(new WorkflowValidationError(
                    "API_KEY_SCOPE_ESCALATION",
                    "scopes",
                    $"Cannot grant scope '{scope}' because the requesting user does not hold that permission."));
            }
        }

        if (errors.Count > 0)
        {
            return ApplicationResult<ApiKeyCreationResult>.ValidationFailed("API key creation failed validation.", errors);
        }

        var randomBytes = RandomNumberGenerator.GetBytes(32);
        var secretPart = Convert.ToHexString(randomBytes).ToLowerInvariant();
        var plaintextKey = $"{KeyPrefixToken}{secretPart}";
        var keyPrefix = plaintextKey[..12];
        var keyHash = ComputeSha256Hex(plaintextKey);

        var entity = new ApiKeyEntity
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            KeyPrefix = keyPrefix,
            KeyHash = keyHash,
            OwnerUserId = ownerUserId,
            ScopesJson = JsonSerializer.Serialize(normalizedScopes),
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc
        };

        dbContext.ApiKeys.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "apikey.created",
                ownerUserId,
                entity.Id.ToString("D"),
                succeeded: true,
                details: $"API key '{entity.Name}' ({entity.KeyPrefix}...) created with {normalizedScopes.Length} scope(s).",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<ApiKeyCreationResult>.Success(
            new ApiKeyCreationResult(MapToMetadata(entity, now), plaintextKey));
    }

    /// <summary>
    /// Lists non-secret API key metadata visible to the caller.
    /// </summary>
    public async Task<IReadOnlyList<ApiKeyMetadata>> ListAsync(
        string? ownerUserId,
        bool includeAllUsers,
        CancellationToken cancellationToken = default)
    {
        IQueryable<ApiKeyEntity> query = dbContext.ApiKeys.AsNoTracking();
        if (!includeAllUsers && !string.IsNullOrWhiteSpace(ownerUserId))
        {
            query = query.Where(k => k.OwnerUserId == ownerUserId);
        }

        var now = timeProvider.GetUtcNow();
        var entities = await query.ToListAsync(cancellationToken);
        return entities
            .OrderByDescending(static k => k.CreatedAtUtc)
            .Select(k => MapToMetadata(k, now))
            .ToArray();
    }

    /// <summary>
    /// Revokes an existing API key.
    /// </summary>
    public async Task<ApplicationResult<ApiKeyMetadata>> RevokeAsync(
        Guid apiKeyId,
        string actorUserId,
        bool canManageAllKeys,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.ApiKeys.SingleOrDefaultAsync(k => k.Id == apiKeyId, cancellationToken);
        if (entity is null)
        {
            return ApplicationResult<ApiKeyMetadata>.NotFound($"API key '{apiKeyId}' was not found.");
        }

        if (!canManageAllKeys && !string.Equals(entity.OwnerUserId, actorUserId, StringComparison.Ordinal))
        {
            return ApplicationResult<ApiKeyMetadata>.NotFound($"API key '{apiKeyId}' was not found.");
        }

        if (entity.RevokedAtUtc.HasValue)
        {
            return ApplicationResult<ApiKeyMetadata>.Conflict($"API key '{apiKeyId}' is already revoked.");
        }

        var now = timeProvider.GetUtcNow();
        entity.RevokedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "apikey.revoked",
                actorUserId,
                entity.Id.ToString("D"),
                succeeded: true,
                details: $"API key '{entity.Name}' ({entity.KeyPrefix}...) revoked.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<ApiKeyMetadata>.Success(MapToMetadata(entity, now));
    }

    /// <summary>
    /// Validates a presented plaintext API key and updates its <c>LastUsedAtUtc</c> timestamp when valid.
    /// </summary>
    public async Task<ApiKeyValidationResult> ValidateAsync(
        string plaintextKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plaintextKey) || !plaintextKey.StartsWith(KeyPrefixToken, StringComparison.Ordinal))
        {
            return new ApiKeyValidationResult(IsValid: false, FailureReason: "Invalid API key format.");
        }

        var hash = ComputeSha256Hex(plaintextKey.Trim());
        var entity = await dbContext.ApiKeys.SingleOrDefaultAsync(k => k.KeyHash == hash, cancellationToken);
        if (entity is null)
        {
            return new ApiKeyValidationResult(IsValid: false, FailureReason: "API key not recognized.");
        }

        var now = timeProvider.GetUtcNow();
        if (entity.RevokedAtUtc.HasValue)
        {
            return new ApiKeyValidationResult(IsValid: false, FailureReason: "API key has been revoked.");
        }

        if (entity.ExpiresAtUtc.HasValue && entity.ExpiresAtUtc.Value <= now)
        {
            return new ApiKeyValidationResult(IsValid: false, FailureReason: "API key has expired.");
        }

        entity.LastUsedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        var scopes = DeserializeScopes(entity.ScopesJson);
        return new ApiKeyValidationResult(
            IsValid: true,
            ApiKeyId: entity.Id,
            OwnerUserId: entity.OwnerUserId,
            KeyName: entity.Name,
            Scopes: scopes);
    }

    /// <summary>
    /// Computes the lowercase hex SHA-256 digest of a plaintext API key.
    /// </summary>
    internal static string ComputeSha256Hex(string plaintext)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Maps a persistence entity to non-secret API key metadata.
    /// </summary>
    private static ApiKeyMetadata MapToMetadata(ApiKeyEntity entity, DateTimeOffset now)
    {
        var isActive = !entity.RevokedAtUtc.HasValue &&
                       (!entity.ExpiresAtUtc.HasValue || entity.ExpiresAtUtc.Value > now);

        return new ApiKeyMetadata(
            entity.Id,
            entity.Name,
            entity.KeyPrefix,
            entity.OwnerUserId,
            DeserializeScopes(entity.ScopesJson),
            entity.CreatedAtUtc,
            entity.ExpiresAtUtc,
            entity.RevokedAtUtc,
            entity.LastUsedAtUtc,
            isActive);
    }

    /// <summary>
    /// Deserializes stored permission scopes safely.
    /// </summary>
    private static IReadOnlyList<string> DeserializeScopes(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
