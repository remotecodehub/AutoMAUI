namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP request payload for generating an LLM-assisted structured workflow proposal.
/// </summary>
public sealed class GenerateWorkflowProposalRequest
{
    /// <summary>
    /// Gets or sets the natural-language description of the desired automation workflow.
    /// </summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets an optional caller-suggested workflow name.
    /// </summary>
    public string? PreferredWorkflowName { get; set; }

    /// <summary>
    /// Gets or sets an optional maximum number of steps to propose.
    /// </summary>
    public int? MaxSteps { get; set; }
}
