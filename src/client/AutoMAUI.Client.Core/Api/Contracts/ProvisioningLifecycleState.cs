namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Represents the unified lifecycle states of an inference compute provisioning operation across all providers.
/// </summary>
public enum ProvisioningLifecycleState
{
    /// <summary>Provisioning has been requested and persisted, awaiting execution.</summary>
    Requested = 0,

    /// <summary>Validating provider credentials or authentication.</summary>
    Authenticating = 1,

    /// <summary>Allocating compute resources on the target provider.</summary>
    Provisioning = 2,

    /// <summary>Executing notebook cells on a notebook-based provider.</summary>
    ExecutingNotebook = 3,

    /// <summary>Installing or validating native inference runtime dependencies.</summary>
    InstallingRuntime = 4,

    /// <summary>Container or virtual machine instance is starting.</summary>
    Starting = 5,

    /// <summary>Downloading or verifying the target GGUF model artifact.</summary>
    DownloadingModel = 6,

    /// <summary>Starting the OpenAI-compatible inference server process.</summary>
    StartingInference = 7,

    /// <summary>Establishing a Cloudflare Quick Tunnel or Named Tunnel.</summary>
    EstablishingTunnel = 8,

    /// <summary>The inference endpoint passed model and generation smoke-test readiness checks.</summary>
    Ready = 9,

    /// <summary>A previously provisioned instance failed health checks or became unreachable.</summary>
    Unhealthy = 10,

    /// <summary>Provisioning or runtime initialization failed with a safe diagnostic error.</summary>
    Failed = 11,

    /// <summary>Explicit termination of the compute instance is in progress.</summary>
    Terminating = 12,

    /// <summary>The compute instance has been terminated.</summary>
    Terminated = 13,

    /// <summary>A batch or notebook-only workload completed execution without exposing a live HTTP inference endpoint.</summary>
    Completed = 14
}
