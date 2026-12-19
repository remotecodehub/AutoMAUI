namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Result of validating a presented API key during authentication.
/// </summary>
/// <param name="IsValid">True when the key matched an active, non-expired, non-revoked record.</param>
/// <param name="ApiKeyId">The matched API key identifier.</param>
/// <param name="OwnerUserId">The owner user identifier.</param>
/// <param name="KeyName">The API key display name.</param>
/// <param name="Scopes">Permission scopes granted to this key.</param>
/// <param name="FailureReason">Safe diagnostic reason when validation fails.</param>
public sealed record ApiKeyValidationResult(
    bool IsValid,
    Guid? ApiKeyId = null,
    string? OwnerUserId = null,
    string? KeyName = null,
    IReadOnlyList<string>? Scopes = null,
    string? FailureReason = null);
