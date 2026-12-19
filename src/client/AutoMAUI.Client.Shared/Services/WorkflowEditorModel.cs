using AutoMAUI.Client.Shared.Api.Contracts;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Represents the mutable form state for creating, editing, and validating a workflow definition.
/// </summary>
public sealed class WorkflowEditorModel
{
    /// <summary>
    /// Gets or sets the workflow name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional workflow description.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the workflow lifecycle status used when updating an existing workflow.
    /// </summary>
    public WorkflowStatus Status { get; set; } = WorkflowStatus.Draft;

    /// <summary>
    /// Gets or sets the expected current revision number for optimistic concurrency updates.
    /// </summary>
    public int? ExpectedRevisionNumber { get; set; }

    /// <summary>
    /// Gets the ordered list of editable workflow steps.
    /// </summary>
    public List<WorkflowStepEditorModel> Steps { get; init; } = [];

    /// <summary>
    /// Creates a new <see cref="WorkflowEditorModel"/> pre-populated with one starter step.
    /// </summary>
    /// <returns>A new starter <see cref="WorkflowEditorModel"/>.</returns>
    public static WorkflowEditorModel CreateNew() => new()
    {
        Steps =
        [
            new WorkflowStepEditorModel
            {
                Id = "step-1",
                ActivityType = "delay",
                Name = "Initial step"
            }
        ]
    };

    /// <summary>
    /// Creates an editable <see cref="WorkflowEditorModel"/> from a persisted <see cref="WorkflowDetailResponse"/>.
    /// </summary>
    /// <param name="detail">The server workflow detail response.</param>
    /// <returns>A populated <see cref="WorkflowEditorModel"/>.</returns>
    public static WorkflowEditorModel FromDetail(WorkflowDetailResponse detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var model = new WorkflowEditorModel
        {
            Name = detail.Name,
            Description = detail.Description,
            Status = detail.Status,
            ExpectedRevisionNumber = detail.CurrentRevisionNumber
        };

        foreach (var step in detail.LatestRevision.Steps)
        {
            model.Steps.Add(WorkflowStepEditorModel.FromDto(step));
        }

        return model;
    }

    /// <summary>
    /// Converts this form model to a <see cref="CreateWorkflowRequest"/>.
    /// </summary>
    /// <returns>The mapped <see cref="CreateWorkflowRequest"/>.</returns>
    public CreateWorkflowRequest ToCreateRequest() => new()
    {
        Name = Name.Trim(),
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        Steps = Steps.Select(static step => step.ToDto()).ToArray()
    };

    /// <summary>
    /// Converts this form model to an <see cref="UpdateWorkflowRequest"/>.
    /// </summary>
    /// <returns>The mapped <see cref="UpdateWorkflowRequest"/>.</returns>
    public UpdateWorkflowRequest ToUpdateRequest() => new()
    {
        Name = Name.Trim(),
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        Status = Status,
        Steps = Steps.Select(static step => step.ToDto()).ToArray(),
        ExpectedRevisionNumber = ExpectedRevisionNumber
    };

    /// <summary>
    /// Converts this form model to a <see cref="ValidateWorkflowRequest"/>.
    /// </summary>
    /// <returns>The mapped <see cref="ValidateWorkflowRequest"/>.</returns>
    public ValidateWorkflowRequest ToValidateRequest() => new()
    {
        Name = Name.Trim(),
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        Steps = Steps.Select(static step => step.ToDto()).ToArray()
    };
}
