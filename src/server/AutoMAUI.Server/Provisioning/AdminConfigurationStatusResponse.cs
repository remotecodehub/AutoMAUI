namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// Secret-free HTTP response DTO reporting which provider and runtime credentials are configured on the Server.
/// Never returns secret values.
/// </summary>
public sealed record AdminConfigurationStatusResponse(
    bool AdminConfigurationEnabled,
    bool RunPodApiKeyConfigured,
    bool VastAiApiKeyConfigured,
    bool LambdaCloudApiKeyConfigured,
    bool HuggingFaceTokenConfigured,
    bool InferenceApiKeyConfigured,
    bool CloudflareTunnelTokenConfigured,
    string? CloudflareTunnelHostname,
    string? DefaultDockerImage,
    DateTimeOffset? UpdatedAtUtc);
