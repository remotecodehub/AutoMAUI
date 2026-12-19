namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Write-only request payload for updating opt-in development backend provider secrets and non-secret runtime defaults.
/// Non-null properties update the corresponding server-side runtime setting; null properties leave existing values unchanged.
/// </summary>
public sealed class UpdateAdminConfigurationRequest
{
    /// <summary>Gets or sets the RunPod API key.</summary>
    public string? RunPodApiKey { get; set; }

    /// <summary>Gets or sets the Vast.ai API key.</summary>
    public string? VastAiApiKey { get; set; }

    /// <summary>Gets or sets the Lambda Cloud API key.</summary>
    public string? LambdaCloudApiKey { get; set; }

    /// <summary>Gets or sets the Hugging Face access token.</summary>
    public string? HuggingFaceToken { get; set; }

    /// <summary>Gets or sets the inference server Bearer API key.</summary>
    public string? InferenceApiKey { get; set; }

    /// <summary>Gets or sets the Cloudflare Named Tunnel token.</summary>
    public string? CloudflareTunnelToken { get; set; }

    /// <summary>Gets or sets the non-secret Cloudflare Named Tunnel hostname.</summary>
    public string? CloudflareTunnelHostname { get; set; }

    /// <summary>Gets or sets the default portable inference Docker image reference.</summary>
    public string? DefaultDockerImage { get; set; }
}
