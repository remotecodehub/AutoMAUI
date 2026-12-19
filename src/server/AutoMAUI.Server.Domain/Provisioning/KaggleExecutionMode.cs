namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Explicitly differentiates Kaggle notebook execution modes supported by Kaggle CLI 2.2.5.
/// </summary>
public enum KaggleExecutionMode
{
    /// <summary>
    /// Interactive notebook preparation (<c>kaggle kernels push --no-run</c>): pushes/updates the notebook
    /// so the user can open and run it through the Kaggle web UI without claiming a ready endpoint.
    /// </summary>
    Interactive = 0,

    /// <summary>
    /// Programmatic kernel execution (<c>kaggle kernels push</c>): submits the notebook for remote batch execution,
    /// polls status through <c>kaggle kernels status</c>, and retrieves outputs via <c>kaggle kernels output</c>.
    /// </summary>
    Programmatic = 1
}
