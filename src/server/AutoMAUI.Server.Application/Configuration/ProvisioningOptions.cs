using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Strongly typed configuration options for Stage 09.01 portable GPU inference infrastructure and external compute providers.
/// All secrets must be supplied via environment variables or secret providers, never hardcoded in source control.
/// </summary>
public sealed class ProvisioningOptions
{
    /// <summary>
    /// Configuration section name for inference provisioning settings.
    /// </summary>
    public const string SectionName = "Provisioning";

    /// <summary>
    /// Gets or sets the default portable AutoMAUI inference Docker image tag deployed on container-based GPU providers.
    /// </summary>
    [Required]
    public string DefaultDockerImage { get; set; } = "ghcr.io/remotecodehub/automaui-inference:latest";

    /// <summary>
    /// Gets or sets the default Hugging Face GGUF repository identifier.
    /// </summary>
    [Required]
    public string DefaultModelRepoId { get; set; } = "Qwen/Qwen2.5-1.5B-Instruct-GGUF";

    /// <summary>
    /// Gets or sets the default GGUF filename.
    /// </summary>
    [Required]
    public string DefaultModelFilename { get; set; } = "qwen2.5-1.5b-instruct-q4_k_m.gguf";

    /// <summary>
    /// Gets or sets the optional Hugging Face model revision or branch.
    /// </summary>
    public string? DefaultModelRevision { get; set; } = "main";

    /// <summary>
    /// Gets or sets the optional Hugging Face authentication token (<c>HF_TOKEN</c>).
    /// Never logged or persisted.
    /// </summary>
    public string? HuggingFaceToken { get; set; }

    /// <summary>
    /// Gets or sets the bearer API key protecting provisioned inference servers (<c>AUTOMAI_INFERENCE_API_KEY</c>).
    /// Never logged or persisted.
    /// </summary>
    public string? InferenceApiKey { get; set; }

    /// <summary>
    /// Gets or sets the default llama.cpp context size.
    /// </summary>
    [Range(256, 131_072)]
    public int DefaultContextSize { get; set; } = 4096;

    /// <summary>
    /// Gets or sets the default GPU layer count (<c>-1</c> offloads all layers).
    /// </summary>
    [Range(-1, 512)]
    public int DefaultGpuLayers { get; set; } = -1;

    /// <summary>
    /// Gets or sets the bounded timeout in seconds for provider API calls.
    /// </summary>
    [Range(5, 600)]
    public int ProviderApiTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets the bounded timeout in seconds for inference health check HTTP requests and smoke tests.
    /// </summary>
    [Range(2, 120)]
    public int HealthCheckTimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Gets or sets an optional maximum lifetime in minutes for provisioned sessions. Disabled (<see langword="null"/>) by default to allow long-running manual GPU sessions.
    /// </summary>
    public int? MaxLifetimeMinutes { get; set; }

    /// <summary>
    /// Gets or sets an optional idle timeout in minutes. Disabled (<see langword="null"/>) by default to avoid unexpected termination of manual GPU sessions.
    /// </summary>
    public int? IdleTimeoutMinutes { get; set; }

    /// <summary>
    /// Gets or sets Cloudflare Tunnel configuration.
    /// </summary>
    public CloudflareTunnelSettings Cloudflare { get; set; } = new();

    /// <summary>
    /// Gets or sets Google Colab notebook provider configuration.
    /// </summary>
    public ColabProviderSettings Colab { get; set; } = new();

    /// <summary>
    /// Gets or sets RunPod compute provider configuration.
    /// </summary>
    public RunPodProviderSettings RunPod { get; set; } = new();

    /// <summary>
    /// Gets or sets Vast.ai compute provider configuration.
    /// </summary>
    public VastAiProviderSettings VastAi { get; set; } = new();

    /// <summary>
    /// Gets or sets Lambda Cloud compute provider configuration.
    /// </summary>
    public LambdaCloudProviderSettings LambdaCloud { get; set; } = new();

    /// <summary>
    /// Gets or sets Kaggle Notebooks free-tier batch/notebook compute provider configuration.
    /// </summary>
    public KaggleProviderSettings Kaggle { get; set; } = new();

    /// <summary>
    /// Gets or sets opt-in administrative runtime configuration settings for desktop setup tests.
    /// Disabled by default (fail-closed).
    /// </summary>
    public AdminConfigurationSettings AdminConfiguration { get; set; } = new();

    /// <summary>
    /// Opt-in administrative secret configuration settings (Stage 09.01 follow-up for desktop setup).
    /// </summary>
    public sealed class AdminConfigurationSettings
    {
        /// <summary>
        /// Gets or sets a value indicating whether the <c>/api/v1/provision/admin/config</c> endpoint is enabled.
        /// Defaults to <see langword="false"/> (fail-closed).
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Gets or sets the server-side bootstrap administrative key required in <c>X-AutoMAUI-Admin-Key</c>.
        /// Never logged or returned in responses.
        /// </summary>
        public string? BootstrapAdminKey { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether non-HTTPS requests are permitted in Development
        /// (for example, over a trusted private LAN during local desktop setup testing).
        /// Always ignored outside Development.
        /// </summary>
        public bool AllowHttpInDevelopment { get; set; }
    }

    /// <summary>
    /// Cloudflare Tunnel configuration for Mode A (Quick Tunnel) and Mode B (Named Tunnel).
    /// </summary>
    public sealed class CloudflareTunnelSettings
    {
        /// <summary>
        /// Gets or sets the optional Cloudflare Named Tunnel token (<c>CLOUDFLARE_TUNNEL_TOKEN</c>). Never logged or persisted.
        /// </summary>
        public string? TunnelToken { get; set; }

        /// <summary>
        /// Gets or sets the optional Cloudflare Named Tunnel name (<c>CLOUDFLARE_TUNNEL_NAME</c>).
        /// </summary>
        public string? TunnelName { get; set; }

        /// <summary>
        /// Gets or sets the optional public hostname bound to the named tunnel (<c>CLOUDFLARE_TUNNEL_HOSTNAME</c>).
        /// </summary>
        public string? TunnelHostname { get; set; }
    }

    /// <summary>
    /// Google Colab notebook provisioning configuration preserving <c>scripts/start.sh</c> conventions.
    /// </summary>
    public sealed class ColabProviderSettings
    {
        /// <summary>
        /// Gets or sets the repository-relative or absolute path to <c>automaui_gguf_inference.ipynb</c>.
        /// </summary>
        public string NotebookPath { get; set; } = "docs/server/colab/automaui_gguf_inference.ipynb";

        /// <summary>
        /// Gets or sets the default Colab session name (<c>AUTOMAI_COLAB_SESSION</c>).
        /// </summary>
        public string DefaultSessionName { get; set; } = "automaui-inference";

        /// <summary>
        /// Gets or sets the default Colab GPU accelerator (<c>AUTOMAI_COLAB_GPU</c>).
        /// </summary>
        public string DefaultGpuType { get; set; } = "T4";

        /// <summary>
        /// Gets or sets the Colab CLI executable name or path (<c>colab</c>).
        /// </summary>
        public string CliExecutable { get; set; } = "colab";

        /// <summary>
        /// Gets or sets the optional base64-encoded Google ADC JSON (<c>AUTOMAI_COLAB_AUTH_B64</c>). Never logged or persisted.
        /// </summary>
        public string? AuthBase64 { get; set; }

        /// <summary>
        /// Gets or sets the optional Colab inference bearer API key (<c>AUTOMAI_COLAB_API_KEY</c>). Never logged or persisted.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets the optional currently known Colab inference endpoint (<c>AUTOMAI_COLAB_ENDPOINT</c>).
        /// </summary>
        public string? Endpoint { get; set; }

        /// <summary>
        /// Gets or sets the notebook execution timeout in seconds.
        /// </summary>
        [Range(10, 1800)]
        public int ExecutionTimeoutSeconds { get; set; } = 300;
    }

    /// <summary>
    /// RunPod API configuration.
    /// </summary>
    public sealed class RunPodProviderSettings
    {
        /// <summary>
        /// Gets or sets the RunPod API base URL.
        /// </summary>
        public string ApiBaseUrl { get; set; } = "https://rest.runpod.io/v1";

        /// <summary>
        /// Gets or sets the RunPod API key (<c>RUNPOD_API_KEY</c>). Never logged or persisted.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets the default RunPod GPU type identifier.
        /// </summary>
        public string DefaultGpuTypeId { get; set; } = "NVIDIA GeForce RTX 4090";

        /// <summary>
        /// Gets or sets the default persistent volume size in GB.
        /// </summary>
        [Range(0, 2000)]
        public int DefaultVolumeInGb { get; set; } = 40;

        /// <summary>
        /// Gets or sets the default container disk size in GB.
        /// </summary>
        [Range(10, 500)]
        public int DefaultContainerDiskInGb { get; set; } = 30;
    }

    /// <summary>
    /// Vast.ai API configuration.
    /// </summary>
    public sealed class VastAiProviderSettings
    {
        /// <summary>
        /// Gets or sets the Vast.ai API base URL.
        /// </summary>
        public string ApiBaseUrl { get; set; } = "https://console.vast.ai/api/v0";

        /// <summary>
        /// Gets or sets the Vast.ai API key (<c>VASTAI_API_KEY</c>). Never logged or persisted.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets the optional maximum hourly USD price filter when searching marketplace offers.
        /// </summary>
        public decimal? MaxHourlyPriceUsd { get; set; } = 1.50m;

        /// <summary>
        /// Gets or sets the default disk allocation in GB.
        /// </summary>
        [Range(10, 2000)]
        public int DefaultDiskGb { get; set; } = 40;
    }

    /// <summary>
    /// Lambda Cloud API configuration.
    /// </summary>
    public sealed class LambdaCloudProviderSettings
    {
        /// <summary>
        /// Gets or sets the Lambda Cloud API base URL.
        /// </summary>
        public string ApiBaseUrl { get; set; } = "https://cloud.lambdalabs.com/api/v1";

        /// <summary>
        /// Gets or sets the Lambda Cloud API key (<c>LAMBDA_API_KEY</c>). Never logged or persisted.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>
        /// Gets or sets the default Lambda Cloud instance type name (e.g. <c>gpu_1x_a10</c>).
        /// </summary>
        public string DefaultInstanceTypeName { get; set; } = "gpu_1x_a10";

        /// <summary>
        /// Gets or sets the default Lambda Cloud region name (e.g. <c>us-east-1</c>).
        /// </summary>
        public string DefaultRegionName { get; set; } = "us-east-1";

        /// <summary>
        /// Gets or sets the configured SSH key name registered in Lambda Cloud (required by Lambda's launch API).
        /// </summary>
        public string? SshKeyName { get; set; }
    }

    /// <summary>
    /// Kaggle Notebooks free-tier GPU compute provider configuration using official Kaggle CLI 2.2.5.
    /// </summary>
    public sealed class KaggleProviderSettings
    {
        /// <summary>
        /// Gets or sets the Kaggle CLI executable name or path (<c>kaggle</c>).
        /// </summary>
        public string CliExecutable { get; set; } = "kaggle";

        /// <summary>
        /// Gets or sets the official Kaggle API token (<c>KAGGLE_API_TOKEN</c>). Never logged or persisted.
        /// </summary>
        public string? ApiToken { get; set; }

        /// <summary>
        /// Gets or sets the Kaggle account username / kernel owner (<c>KAGGLE_USERNAME</c>).
        /// </summary>
        public string? Username { get; set; }

        /// <summary>
        /// Gets or sets the Kaggle kernel slug (either <c>slug</c> or <c>owner/slug</c>, via <c>AUTOMAI_KAGGLE_KERNEL</c>).
        /// </summary>
        public string? KernelSlug { get; set; }

        /// <summary>
        /// Gets or sets the repository-relative or absolute path to the Kaggle notebook template.
        /// </summary>
        public string NotebookPath { get; set; } = "docs/server/kaggle/automaui_gguf_inference.ipynb";

        /// <summary>
        /// Gets or sets the preferred Kaggle hardware accelerator (e.g. <c>NvidiaTeslaT4</c>, <c>NvidiaL4</c>, <c>None</c>).
        /// </summary>
        public string DefaultAccelerator { get; set; } = "NvidiaTeslaT4";

        /// <summary>
        /// Gets or sets the explicit default Kaggle execution mode (<c>Interactive</c> or <c>Programmatic</c>).
        /// </summary>
        public string DefaultExecutionMode { get; set; } = "Programmatic";

        /// <summary>
        /// Gets or sets the bounded execution timeout in seconds passed to <c>kaggle kernels push -t</c>.
        /// </summary>
        [Range(30, 3600)]
        public int ExecutionTimeoutSeconds { get; set; } = 600;

        /// <summary>
        /// Gets or sets the polling interval in seconds for bounded programmatic status checks.
        /// </summary>
        [Range(1, 120)]
        public int PollingIntervalSeconds { get; set; } = 15;

        /// <summary>
        /// Gets or sets the maximum number of explicit execution retry attempts.
        /// </summary>
        [Range(1, 5)]
        public int MaxExecutionAttempts { get; set; } = 2;

        /// <summary>
        /// Gets or sets the optional local directory where Kaggle kernel outputs are downloaded and validated.
        /// </summary>
        public string? OutputDirectory { get; set; }
    }
}
