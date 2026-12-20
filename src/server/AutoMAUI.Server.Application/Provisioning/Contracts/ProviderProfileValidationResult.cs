using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Granular credential health classification distinguishing missing, malformed, expired, revoked,
/// refresh-failed, and provider-authorized states.
/// </summary>
public enum CredentialValidationStatus
{
    /// <summary>Credential is present, well-formed, and verified usable.</summary>
    Valid = 0,
    /// <summary>Profile is disabled and cannot be used.</summary>
    Disabled = 1,
    /// <summary>Secret reference is unset or does not resolve in Secret Store or environment.</summary>
    Missing = 2,
    /// <summary>Resolved secret payload fails format validation (e.g., invalid base64 or missing ADC JSON fields).</summary>
    Malformed = 3,
    /// <summary>Provider or OAuth token endpoint reported the credential is expired.</summary>
    Expired = 4,
    /// <summary>Provider or OAuth token endpoint reported the credential or refresh token was revoked (e.g. invalid_grant).</summary>
    Revoked = 5,
    /// <summary>Token refresh attempt failed due to a transient or non-specific OAuth error.</summary>
    RefreshFailed = 6,
    /// <summary>Provider rejected the credential as unauthorized (HTTP 401/403).</summary>
    Unauthorized = 7,
    /// <summary>External provider endpoint could not be reached to perform live verification.</summary>
    ProviderUnavailable = 8
}

/// <summary>
/// Non-secret validation result for a configured <see cref="ProviderAccountProfile"/>.
/// Distinguishes local secret-reference resolution from live provider authorization checks.
/// </summary>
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
