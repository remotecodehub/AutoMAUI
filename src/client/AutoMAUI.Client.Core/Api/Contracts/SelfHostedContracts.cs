using System.Text.Json.Serialization;

namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Identifies the OpenAI-compatible self-hosted inference backend server family.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SelfHostedBackendKind
{
    /// <summary>Generic OpenAI-compatible HTTP inference server.</summary>
    OpenAiCompatible = 0,

    /// <summary>llama.cpp HTTP server.</summary>
    LlamaCpp = 1,

    /// <summary>vLLM OpenAI-compatible API server.</summary>
    Vllm = 2,

    /// <summary>LM Studio local/LAN OpenAI-compatible server.</summary>
    LmStudio = 3,

    /// <summary>Ollama server exposing its OpenAI-compatible API.</summary>
    Ollama = 4
}

/// <summary>Lifecycle and validation state of a self-hosted inference profile.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SelfHostedProfileStatus
{
    /// <summary>Profile has not yet passed validation and single-model discovery.</summary>
    Unvalidated = 0,

    /// <summary>Profile passed connectivity, authentication, and single-model discovery validation.</summary>
    Valid = 1,

    /// <summary>Profile is currently connected as the active dynamic inference provider.</summary>
    Connected = 2,

    /// <summary>The configured endpoint could not be reached.</summary>
    Unreachable = 3,

    /// <summary>The endpoint rejected authentication (HTTP 401/403).</summary>
    AuthFailed = 4,

    /// <summary>Model discovery failed because zero or multiple models were returned.</summary>
    ModelDiscoveryFailed = 5
}

/// <summary>Secret-free DTO representing a self-hosted OpenAI-compatible inference profile.</summary>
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

/// <summary>Response envelope listing self-hosted inference profiles.</summary>
public sealed record SelfHostedProfileListResponse(IReadOnlyList<SelfHostedProfileDto> Items, int Count);

/// <summary>Request payload for creating a self-hosted inference profile.</summary>
public sealed record CreateSelfHostedProfileRequest(
    string Name,
    SelfHostedBackendKind BackendKind,
    string BaseUrl,
    bool AllowPrivateNetwork = false,
    bool RequiresApiKey = false,
    string? ApiKey = null);

/// <summary>Request payload for updating a self-hosted inference profile.</summary>
public sealed record UpdateSelfHostedProfileRequest(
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
