namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Non-secret metadata describing an issued API key.</summary>
public sealed record ApiKeyMetadata(
    Guid Id,
    string Name,
    string KeyPrefix,
    string OwnerUserId,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    bool IsActive);
