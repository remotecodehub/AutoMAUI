namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents the lifecycle state of a tracked workflow execution record returned by AutoMAUI Server.
/// </summary>
public enum WorkflowExecutionStatus
{
    /// <summary>
    /// The execution record has been created and is awaiting start.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// The execution is currently running.
    /// </summary>
    Running = 1,

    /// <summary>
    /// The execution completed successfully.
    /// </summary>
    Completed = 2,

    /// <summary>
    /// The execution terminated due to an error.
    /// </summary>
    Failed = 3,

    /// <summary>
    /// The execution was canceled before completion.
    /// </summary>
    Canceled = 4
}
