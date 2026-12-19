namespace AutoMAUI.Server.Application.Workflows.Activities;

/// <summary>
/// Describes whether a recognized activity identifier is currently executable by the workflow runtime.
/// </summary>
public enum ActivitySupportStatus
{
    /// <summary>
    /// The activity is registered in the runtime and can be translated and executed.
    /// </summary>
    Executable = 0,

    /// <summary>
    /// The activity identifier is recognized in the catalog but is not yet implemented for execution.
    /// </summary>
    NotImplemented = 1
}
