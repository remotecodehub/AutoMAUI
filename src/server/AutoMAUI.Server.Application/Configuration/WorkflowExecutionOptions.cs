using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents operational settings for deterministic workflow execution.
/// </summary>
public sealed class WorkflowExecutionOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="WorkflowExecutionOptions"/>.
    /// </summary>
    public const string SectionName = "WorkflowExecution";

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, allowed for a single workflow execution before cancellation.
    /// </summary>
    [Range(1, 3600)]
    public int ExecutionTimeoutSeconds { get; set; } = 60;
}
