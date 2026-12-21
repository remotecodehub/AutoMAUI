namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Describes a single input parameter exposed by an authoring catalog action or built-in Elsa activity.
/// </summary>
/// <param name="Name">The parameter key name.</param>
/// <param name="Type">The declared parameter data type.</param>
/// <param name="Required">Whether the parameter is required.</param>
/// <param name="Description">Human-readable description of the parameter.</param>
/// <param name="DefaultValueJson">Optional raw JSON default value.</param>
/// <param name="AllowedValuesJson">Optional raw JSON allowed values.</param>
/// <param name="Sensitive">Whether the parameter holds sensitive content.</param>
public sealed record WorkflowAuthoringParameterMetadata(
    string Name,
    string Type,
    bool Required,
    string Description,
    string? DefaultValueJson,
    IReadOnlyList<string> AllowedValuesJson,
    bool Sensitive,
    WorkflowAuthoringNumericConstraints? NumericConstraints = null,
    WorkflowAuthoringStringConstraints? StringConstraints = null);
