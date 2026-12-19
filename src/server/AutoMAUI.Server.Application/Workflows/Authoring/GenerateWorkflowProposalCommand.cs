namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Command requesting an LLM-assisted structured workflow proposal from a natural-language description.
/// </summary>
/// <param name="Prompt">The natural-language description of the desired automation workflow.</param>
/// <param name="PreferredWorkflowName">Optional caller-suggested workflow name.</param>
/// <param name="MaxSteps">Optional maximum number of steps to request (bounded by server limits).</param>
public sealed record GenerateWorkflowProposalCommand(
    string Prompt,
    string? PreferredWorkflowName = null,
    int? MaxSteps = null);
