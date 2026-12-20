namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Non-secret validation result returned by <c>POST /api/v1/provider-profiles/{id}/validate</c>.</summary>
public sealed record ProviderProfileValidationResult(
    Guid ProfileId,
    ComputeProviderKind Provider,
    string Name,
    bool IsValid,
    bool SecretReferencePresent,
    string DiagnosticMessage,
    DateTimeOffset ValidatedAtUtc,
    CredentialValidationStatus CredentialStatus = CredentialValidationStatus.Valid,
    bool VerifiedWithProvider = false,
    string? RecommendedAction = null);
