namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Secret-free compute provider account profile returned by <c>/api/v1/provider-profiles</c>.</summary>
public sealed record ProviderAccountProfileResponse(
    Guid Id,
    ComputeProviderKind Provider,
    string DisplayName,
    string? AccountIdentifier,
    bool IsEnabled,
    bool IsDefault,
    string NonSecretConfigJson,
    string SecretReference,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? LastUsedAtUtc);
