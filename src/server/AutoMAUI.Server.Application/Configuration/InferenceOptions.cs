using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents optional GGUF inference provider configuration and resource limits.
/// </summary>
public sealed class InferenceOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="InferenceOptions"/>.
    /// </summary>
    public const string SectionName = "Inference";

    /// <summary>
    /// Provider mode that disables inference cleanly without requiring an endpoint or model.
    /// </summary>
    public const string DisabledProvider = "Disabled";

    /// <summary>
    /// Provider mode targeting an OpenAI-compatible HTTP inference endpoint such as a <c>llama.cpp</c> server.
    /// </summary>
    public const string OpenAiCompatibleHttpProvider = "OpenAiCompatibleHttp";

    /// <summary>
    /// Provider mode executing a local GGUF model in-process via LLamaSharp.
    /// </summary>
    public const string EmbeddedLlamaSharpProvider = "EmbeddedLlamaSharp";

    /// <summary>
    /// Gets or sets an optional flag indicating whether inference is explicitly enabled.
    /// When <see langword="false"/>, inference is disabled. When <see langword="null"/> (omitted),
    /// missing endpoint or model-path configuration is treated as <c>NotConfigured</c> rather than a startup failure.
    /// When <see langword="true"/>, the selected provider's required settings (such as <see cref="Endpoint"/>) are enforced strictly at startup.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>
    /// Gets or sets the selected inference provider mode (<c>Disabled</c>, <c>OpenAiCompatibleHttp</c>, or <c>EmbeddedLlamaSharp</c>).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Provider { get; set; } = DisabledProvider;

    /// <summary>
    /// Gets or sets the base HTTP/HTTPS endpoint URL for remote or local HTTP inference servers.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// Gets or sets the configured model identifier requested from the inference provider.
    /// </summary>
    public string? ModelId { get; set; }

    /// <summary>
    /// Gets or sets an optional API credential supplied via environment or secret configuration.
    /// Never hardcode credentials in source control or log this value.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, for a structured generation request.
    /// </summary>
    [Range(1, 600)]
    public int RequestTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, to establish a TCP/TLS connection to a remote inference endpoint.
    /// </summary>
    [Range(1, 600)]
    public int ConnectionTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, for a remote endpoint health/readiness probe.
    /// </summary>
    [Range(1, 600)]
    public int HealthCheckTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, for provider initialization and warm-up.
    /// </summary>
    [Range(1, 600)]
    public int WarmUpTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Gets or sets a value indicating whether non-loopback remote HTTP inference endpoints (such as public Colab tunnels) must use HTTPS.
    /// </summary>
    public bool RequireHttpsForRemoteEndpoints { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum combined character length allowed for generation prompts.
    /// </summary>
    [Range(1, 262_144)]
    public int MaxRequestCharacters { get; set; } = 16_384;

    /// <summary>
    /// Gets or sets the maximum permitted response payload size in bytes.
    /// </summary>
    [Range(1, 262_144)]
    public int MaxResponseBytes { get; set; } = 65_536;

    /// <summary>
    /// Gets or sets the maximum number of concurrent generation requests allowed against the provider.
    /// </summary>
    [Range(1, 32)]
    public int MaxConcurrentRequests { get; set; } = 2;

    /// <summary>
    /// Gets or sets a value indicating whether the configured HTTP endpoint supports readiness/warm-up probing.
    /// </summary>
    public bool SupportsModelWarmUp { get; set; } = true;

    /// <summary>
    /// Gets or sets configuration options for the embedded in-process LLamaSharp GGUF provider.
    /// </summary>
    public EmbeddedGgufOptions Embedded { get; set; } = new();

    /// <summary>
    /// Gets a value indicating whether an inference provider is enabled and has its minimum required target configured.
    /// </summary>
    public bool IsConfigured
    {
        get
        {
            if (Enabled == false)
            {
                return false;
            }

            var provider = (Provider ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(provider) ||
                string.Equals(provider, DisabledProvider, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(provider, OpenAiCompatibleHttpProvider, StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(Endpoint);
            }

            if (string.Equals(provider, EmbeddedLlamaSharpProvider, StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(Embedded?.ModelPath);
            }

            return true;
        }
    }
}
