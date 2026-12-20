using AutoMAUI.Server.Domain.Inference;

namespace AutoMAUI.Server.Application.Inference.SelfHosted;

/// <summary>
/// Secret-free DTO representing a self-hosted OpenAI-compatible inference profile.
/// Never contains or exposes plaintext API keys.
/// </summary>
public sealed record SelfHostedProfileDto(
    Guid Id,
    string Name,
    SelfHostedBackendKind BackendKind,
    string BaseUrl,
    bool AllowPrivateNetwork,
    bool RequiresApiKey,
    bool HasApiKeyConfigured,
    string? SecretReference,
    string? DiscoveredModelId,
    SelfHostedProfileStatus Status,
    bool IsActive,
    bool CanConnect,
    DateTimeOffset? LastValidatedAtUtc,
    DateTimeOffset? LastHealthCheckAtUtc,
    string? LastErrorCode,
    string? LastErrorMessage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary>Command to create a new self-hosted inference profile with an optional write-only API key.</summary>
public sealed record CreateSelfHostedProfileCommand(
    string Name,
    SelfHostedBackendKind BackendKind,
    string BaseUrl,
    bool AllowPrivateNetwork = false,
    bool RequiresApiKey = false,
    string? ApiKey = null);

/// <summary>Command to update an existing self-hosted inference profile and optionally replace or clear its API key.</summary>
public sealed record UpdateSelfHostedProfileCommand(
    string Name,
    SelfHostedBackendKind BackendKind,
    string BaseUrl,
    bool AllowPrivateNetwork = false,
    bool RequiresApiKey = false,
    string? NewApiKey = null,
    bool ClearApiKey = false);

/// <summary>Structured result returned when validating a self-hosted endpoint and discovering its single usable model.</summary>
public sealed record SelfHostedValidationResult(
    Guid ProfileId,
    bool IsValid,
    SelfHostedProfileStatus Status,
    string? DiscoveredModelId,
    int DiscoveredModelCount,
    IReadOnlyList<string> DiscoveredModelIds,
    string? ErrorCode,
    string DiagnosticMessage,
    double? LatencyMilliseconds,
    DateTimeOffset ValidatedAtUtc);

/// <summary>Structured live health-check result for a self-hosted inference profile.</summary>
public sealed record SelfHostedHealthResult(
    Guid ProfileId,
    bool IsHealthy,
    SelfHostedProfileStatus Status,
    string? DiscoveredModelId,
    string? ErrorCode,
    string DiagnosticMessage,
    double? LatencyMilliseconds,
    DateTimeOffset CheckedAtUtc);

/// <summary>Result of SSRF and network-destination validation for a self-hosted endpoint.</summary>
public sealed record SelfHostedDestinationValidationResult(
    bool IsAllowed,
    Uri? ValidatedUri,
    string? ErrorCode,
    string? SafeErrorMessage);
