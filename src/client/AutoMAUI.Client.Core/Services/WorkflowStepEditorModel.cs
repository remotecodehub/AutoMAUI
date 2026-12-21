using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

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

    /// <summary>Replaces this step's parameter set with the named inputs of the newly selected action.</summary>
    /// <param name="metadata">The Server-discovered action metadata.</param>
    public void ApplyActionMetadata(WorkflowAuthoringActionMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ActivityType = metadata.ActivityType;
        if (string.IsNullOrWhiteSpace(Name)) Name = metadata.DisplayName;
        Parameters.Clear();
        foreach (var input in metadata.Inputs)
            Parameters.Add(new WorkflowParameterEditorModel { Key = input.Name, Value = input.DefaultValueJson is null ? string.Empty : JsonScalar(input.DefaultValueJson) });
        if (string.Equals(metadata.Source, "CustomManifest", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(metadata.ManifestId) && !string.IsNullOrWhiteSpace(metadata.ManifestVersion))
        {
            Parameters.Add(new WorkflowParameterEditorModel { Key = "manifestId", Value = metadata.ManifestId });
            Parameters.Add(new WorkflowParameterEditorModel { Key = "manifestVersion", Value = metadata.ManifestVersion });
        }
    }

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

    /// <summary>Converts a JSON scalar default into the value string used by Elsa's workflow parameter contract.</summary>
    private static string JsonScalar(string value)
    {
        try { using var document = System.Text.Json.JsonDocument.Parse(value); var item = document.RootElement; return item.ValueKind == System.Text.Json.JsonValueKind.String ? item.GetString() ?? string.Empty : item.ToString(); }
        catch (System.Text.Json.JsonException) { return value; }
    }
}
