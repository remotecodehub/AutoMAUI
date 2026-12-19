using AutoMAUI.Client.Shared.Api.Contracts;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Represents a mutable declarative workflow step inside the workflow editor form.
/// </summary>
public sealed class WorkflowStepEditorModel
{
    /// <summary>
    /// Gets or sets the step identifier unique within the workflow revision.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the declarative activity type identifier.
    /// </summary>
    public string ActivityType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the human-readable step name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets the editable list of key/value step parameters.
    /// </summary>
    public List<WorkflowParameterEditorModel> Parameters { get; init; } = [];

    /// <summary>
    /// Converts this editor model into a <see cref="WorkflowStepDto"/> for API submission.
    /// </summary>
    /// <returns>The mapped <see cref="WorkflowStepDto"/>.</returns>
    public WorkflowStepDto ToDto()
    {
        Dictionary<string, string>? parameters = null;
        if (Parameters.Count > 0)
        {
            parameters = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in Parameters)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key))
                {
                    parameters[entry.Key.Trim()] = entry.Value ?? string.Empty;
                }
            }

            if (parameters.Count == 0)
            {
                parameters = null;
            }
        }

        return new WorkflowStepDto
        {
            Id = Id.Trim(),
            ActivityType = ActivityType.Trim(),
            Name = Name.Trim(),
            Parameters = parameters
        };
    }

    /// <summary>
    /// Creates an editable <see cref="WorkflowStepEditorModel"/> from an API <see cref="WorkflowStepDto"/>.
    /// </summary>
    /// <param name="dto">The source API step DTO.</param>
    /// <returns>A populated <see cref="WorkflowStepEditorModel"/>.</returns>
    public static WorkflowStepEditorModel FromDto(WorkflowStepDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var model = new WorkflowStepEditorModel
        {
            Id = dto.Id,
            ActivityType = dto.ActivityType,
            Name = dto.Name
        };

        if (dto.Parameters is not null)
        {
            foreach (var (key, value) in dto.Parameters)
            {
                model.Parameters.Add(new WorkflowParameterEditorModel
                {
                    Key = key,
                    Value = value
                });
            }
        }

        return model;
    }
}
