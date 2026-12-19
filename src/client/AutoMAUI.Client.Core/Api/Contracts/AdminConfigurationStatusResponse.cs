namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Secret-free metadata response describing which backend provisioning and inference secrets are configured.
/// Never contains actual secret values.
/// </summary>
/// <param name="AdminConfigurationEnabled">Whether the opt-in development administrative configuration endpoint is enabled on the Server.</param>
/// <param name="RunPodApiKeyConfigured">Whether a RunPod API key is configured on the Server.</param>
/// <param name="VastAiApiKeyConfigured">Whether a Vast.ai API key is configured on the Server.</param>
/// <param name="LambdaCloudApiKeyConfigured">Whether a Lambda Cloud API key is configured on the Server.</param>
/// <param name="HuggingFaceTokenConfigured">Whether a Hugging Face token is configured on the Server.</param>
/// <param name="InferenceApiKeyConfigured">Whether an inference Bearer API key is configured on the Server.</param>
/// <param name="CloudflareTunnelTokenConfigured">Whether a Cloudflare Named Tunnel token is configured on the Server.</param>
/// <param name="CloudflareTunnelHostname">The configured non-secret Cloudflare Tunnel hostname, if any.</param>
/// <param name="DefaultDockerImage">The server's configured canonical Docker image reference for GPU providers.</param>
/// <param name="UpdatedAtUtc">UTC timestamp when configuration metadata was last updated in memory, if any.</param>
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
