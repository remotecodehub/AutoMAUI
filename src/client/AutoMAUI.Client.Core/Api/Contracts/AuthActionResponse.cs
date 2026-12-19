namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Generic non-secret acknowledgment returned by authentication action endpoints.</summary>
public sealed record AuthActionResponse(
    bool? Sent = null,
    bool? TwoFactorEnabled = null,
    bool? Changed = null,
    bool? MustChangePassword = null,
    bool? Reset = null,
    bool? Verified = null,
    string? Message = null);
