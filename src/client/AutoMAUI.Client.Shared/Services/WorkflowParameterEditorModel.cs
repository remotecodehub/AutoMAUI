namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Represents a mutable key/value parameter entry inside the workflow step editor form.
/// </summary>
public sealed class WorkflowParameterEditorModel
{
    /// <summary>
    /// Gets or sets the parameter key.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the parameter value.
    /// </summary>
    public string Value { get; set; } = string.Empty;
}
