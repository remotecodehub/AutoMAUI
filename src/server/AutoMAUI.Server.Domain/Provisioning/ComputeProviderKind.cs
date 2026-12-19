namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Identifies the compute provider hosting an AutoMAUI inference runtime.
/// </summary>
public enum ComputeProviderKind
{
    /// <summary>
    /// Google Colab notebook-based GPU/CPU inference runtime.
    /// </summary>
    GoogleColab = 0,

    /// <summary>
    /// RunPod Docker-based GPU compute provider.
    /// </summary>
    RunPod = 1,

    /// <summary>
    /// Vast.ai marketplace Docker-based GPU compute provider.
    /// </summary>
    VastAi = 2,

    /// <summary>
    /// Lambda Cloud VM-based GPU compute provider.
    /// </summary>
    LambdaCloud = 3
}
