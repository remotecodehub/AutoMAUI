namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Non-secret metadata describing an encrypted secret persisted on AutoMAUI Server.
/// Never contains the secret value.
/// </summary>
public sealed record SecretMetadataResponse(
    string Reference,
    ComputeProviderKind? Provider,
    string Category,
    string? Description,
    int KeyVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? LastRotatedAtUtc);

/// <summary>
/// Paginated or filtered list of non-secret metadata entries returned by <c>GET /api/v1/secrets</c>.
/// </summary>
public sealed record SecretListResponse(
    IReadOnlyList<SecretMetadataResponse> Items,
    int Count);

/// <summary>
/// Write-only request payload for creating an encrypted secret on AutoMAUI Server.
/// </summary>
public sealed record CreateSecretRequest(
    string Reference,
    string Value,
    ComputeProviderKind? Provider = null,
    string? Category = null,
    string? Description = null);

/// <summary>
/// Write-only request payload for updating or rotating an existing encrypted secret on AutoMAUI Server.
/// </summary>
public sealed record RotateSecretRequest(
    string Value,
    ComputeProviderKind? Provider = null,
    string? Category = null,
    string? Description = null);

/// <summary>
/// Request payload for validating a <c>secret:...</c> or legacy <c>env:...</c> reference.
/// </summary>
public sealed record ValidateSecretReferenceRequest(string Reference);

/// <summary>
/// Non-secret validation response returned by <c>POST /api/v1/secrets/validate</c>.
/// </summary>
public sealed record SecretReferenceValidationResponse(
    string Reference,
    string SourceKind,
    bool IsValid,
    string DiagnosticMessage,
    DateTimeOffset ValidatedAtUtc);
