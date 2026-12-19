namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents the lifecycle state of a workflow definition returned by AutoMAUI Server.
/// </summary>
public enum WorkflowStatus
{
    /// <summary>
    /// The workflow is being authored and has not been activated.
    /// </summary>
    Draft = 0,

    /// <summary>
    /// The workflow is active and ready for use.
    /// </summary>
    Active = 1,

    /// <summary>
    /// The workflow is archived and excluded from normal authoring updates until reactivated.
    /// </summary>
    Archived = 2
}
