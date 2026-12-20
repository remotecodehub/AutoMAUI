using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Centralized SQLite-backed <see cref="ISecretStore"/> encrypting all secret values at rest with authenticated AES-256-GCM
/// via <see cref="DurableSecretKeyRing"/>. Never logs or returns plaintext values in metadata or audit entries.
/// </summary>
internal sealed partial class EncryptedSecretStore(
    AutoMauiDbContext dbContext,
    DurableSecretKeyRing keyRing,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider,
    ILogger<EncryptedSecretStore> logger) : ISecretStore
{
    /// <summary>
    /// Strict allowlist pattern for stable secret references (<c>secret:provider.account</c>).
    /// </summary>
    [GeneratedRegex(@"^secret:[a-z0-9][a-z0-9._-]{1,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSecretReferencePattern();

    /// <summary>
    /// Normalizes a user-supplied secret key or reference into canonical lowercase <c>secret:&lt;name&gt;</c> form.
    /// </summary>
    internal static string NormalizeReference(string rawReference)
    {
        var trimmed = (rawReference ?? string.Empty).Trim().ToLowerInvariant();
        if (trimmed.StartsWith(ISecretStore.ReferencePrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        return $"{ISecretStore.ReferencePrefix}{trimmed}";
    }

    /// <summary>
    /// Checks whether a normalized reference conforms to the allowed <c>secret:...</c> syntax.
    /// </summary>
    internal static bool IsValidSecretReference(string? reference) =>
        !string.IsNullOrWhiteSpace(reference) && ValidSecretReferencePattern().IsMatch(reference.Trim().ToLowerInvariant());

    /// <summary>
    /// Creates a new encrypted secret or rotates an existing secret without requiring a server restart.
    /// </summary>
    public async Task<ApplicationResult<SecretMetadata>> UpsertAsync(
        string actorUserId,
        string reference,
        string plaintextValue,
        ComputeProviderKind? provider,
        string? category,
        string? description,
        bool overwriteExisting,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedRef = NormalizeReference(reference);
        var errors = new List<WorkflowValidationError>();

        if (!IsValidSecretReference(normalizedRef))
        {
            errors.Add(new WorkflowValidationError(
                "SECRET_REFERENCE_INVALID",
                "reference",
                "Secret reference must match 'secret:<name>' using lowercase letters, digits, dots, underscores, or hyphens (2-128 chars)."));
        }

        if (string.IsNullOrWhiteSpace(plaintextValue))
        {
            errors.Add(new WorkflowValidationError(
                "SECRET_VALUE_REQUIRED",
                "value",
                "Secret value is required and cannot be empty."));
        }
        else if (plaintextValue.Length > 65_536)
        {
            errors.Add(new WorkflowValidationError(
                "SECRET_VALUE_TOO_LARGE",
                "value",
                "Secret value exceeds maximum permitted length (65536 characters)."));
        }

        if (provider.HasValue && !Enum.IsDefined(provider.Value))
        {
            errors.Add(new WorkflowValidationError(
                "SECRET_PROVIDER_INVALID",
                "provider",
                "Unsupported compute provider."));
        }

        if (errors.Count > 0)
        {
            return ApplicationResult<SecretMetadata>.ValidationFailed("Secret validation failed.", errors);
        }

        var existing = await dbContext.EncryptedSecrets
            .SingleOrDefaultAsync(s => s.Reference == normalizedRef, cancellationToken);

        if (existing is not null && !overwriteExisting)
        {
            return ApplicationResult<SecretMetadata>.Conflict(
                $"Secret '{normalizedRef}' already exists. Use PUT to rotate or update an existing secret.");
        }

        var now = timeProvider.GetUtcNow();
        var encryptedEnvelope = keyRing.Encrypt(normalizedRef, plaintextValue);
        var normalizedCategory = string.IsNullOrWhiteSpace(category) ? "ProviderCredential" : category.Trim();
        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        string auditEvent;
        if (existing is null)
        {
            existing = new EncryptedSecretEntity
            {
                Id = Guid.NewGuid(),
                Reference = normalizedRef,
                Provider = provider.HasValue ? (int)provider.Value : null,
                Category = normalizedCategory,
                Description = normalizedDescription,
                EncryptedValue = encryptedEnvelope,
                KeyVersion = 1,
                CreatedByUserId = actorUserId,
                UpdatedByUserId = actorUserId,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                LastRotatedAtUtc = null
            };
            dbContext.EncryptedSecrets.Add(existing);
            auditEvent = "secret.created";
        }
        else
        {
            existing.EncryptedValue = encryptedEnvelope;
            existing.KeyVersion += 1;
            existing.Provider = provider.HasValue ? (int)provider.Value : existing.Provider;
            if (!string.IsNullOrWhiteSpace(category))
            {
                existing.Category = normalizedCategory;
            }

            if (description is not null)
            {
                existing.Description = normalizedDescription;
            }

            existing.UpdatedByUserId = actorUserId;
            existing.UpdatedAtUtc = now;
            existing.LastRotatedAtUtc = now;
            auditEvent = "secret.rotated";
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                auditEvent,
                actorUserId,
                normalizedRef,
                succeeded: true,
                details: $"Secret '{normalizedRef}' stored (version {existing.KeyVersion}, category={existing.Category}).",
                ipAddress,
                now),
            cancellationToken);

        logger.LogInformation("Stored encrypted secret {SecretReference} (version {KeyVersion}).", normalizedRef, existing.KeyVersion);
        return ApplicationResult<SecretMetadata>.Success(MapToMetadata(existing));
    }

    /// <summary>
    /// Decrypts and returns a secret value for internal runtime execution only.
    /// </summary>
    public async Task<string?> GetValueAsync(string reference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var normalizedRef = NormalizeReference(reference);
        if (!IsValidSecretReference(normalizedRef))
        {
            return null;
        }

        var entity = await dbContext.EncryptedSecrets
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Reference == normalizedRef, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        return keyRing.Decrypt(entity.Reference, entity.EncryptedValue);
    }

    /// <summary>
    /// Deletes a stored secret from the encrypted database table.
    /// </summary>
    public async Task<ApplicationResult<bool>> DeleteAsync(
        string actorUserId,
        string reference,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedRef = NormalizeReference(reference);
        var entity = await dbContext.EncryptedSecrets
            .SingleOrDefaultAsync(s => s.Reference == normalizedRef, cancellationToken);

        if (entity is null)
        {
            return ApplicationResult<bool>.NotFound($"Secret '{normalizedRef}' was not found.");
        }

        dbContext.EncryptedSecrets.Remove(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "secret.deleted",
                actorUserId,
                normalizedRef,
                succeeded: true,
                details: $"Deleted encrypted secret '{normalizedRef}'.",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        logger.LogInformation("Deleted encrypted secret {SecretReference}.", normalizedRef);
        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Checks whether a secret exists for the specified reference without decrypting it.
    /// </summary>
    public async Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }

        var normalizedRef = NormalizeReference(reference);
        if (!IsValidSecretReference(normalizedRef))
        {
            return false;
        }

        return await dbContext.EncryptedSecrets
            .AsNoTracking()
            .AnyAsync(s => s.Reference == normalizedRef, cancellationToken);
    }

    /// <summary>
    /// Retrieves non-secret metadata for a single stored secret.
    /// </summary>
    public async Task<ApplicationResult<SecretMetadata>> GetMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        var normalizedRef = NormalizeReference(reference);
        var entity = await dbContext.EncryptedSecrets
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Reference == normalizedRef, cancellationToken);

        return entity is null
            ? ApplicationResult<SecretMetadata>.NotFound($"Secret '{normalizedRef}' was not found.")
            : ApplicationResult<SecretMetadata>.Success(MapToMetadata(entity));
    }

    /// <summary>
    /// Lists non-secret metadata for all stored secrets, optionally filtered by compute provider.
    /// </summary>
    public async Task<IReadOnlyList<SecretMetadata>> ListMetadataAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<EncryptedSecretEntity> query = dbContext.EncryptedSecrets.AsNoTracking();
        if (provider.HasValue)
        {
            var providerInt = (int)provider.Value;
            query = query.Where(s => s.Provider == providerInt);
        }

        var entities = await query.ToListAsync(cancellationToken);
        return entities
            .OrderBy(static e => e.Reference, StringComparer.Ordinal)
            .Select(MapToMetadata)
            .ToArray();
    }

    /// <summary>
    /// Maps a persistence entity to non-secret <see cref="SecretMetadata"/>.
    /// </summary>
    private static SecretMetadata MapToMetadata(EncryptedSecretEntity entity)
    {
        return new SecretMetadata(
            entity.Reference,
            entity.Provider.HasValue ? (ComputeProviderKind)entity.Provider.Value : null,
            entity.Category,
            entity.Description,
            entity.KeyVersion,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.LastRotatedAtUtc);
    }
}
