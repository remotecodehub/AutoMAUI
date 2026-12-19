namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Represents the lifecycle state of the configured GGUF model on the AutoMAUI server.
/// </summary>
public enum ModelDownloadState
{
    /// <summary>No model source or local model path is configured.</summary>
    NotConfigured = 0,

    /// <summary>A model source is configured, but the file is not yet available locally.</summary>
    Configured = 1,

    /// <summary>The model file is currently being downloaded.</summary>
    Downloading = 2,

    /// <summary>A valid model file is available on local storage.</summary>
    Available = 3,

    /// <summary>The most recent model download attempt failed.</summary>
    Failed = 4,

    /// <summary>The most recent model download attempt was canceled.</summary>
    Canceled = 5
}
