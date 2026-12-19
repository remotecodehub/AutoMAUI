namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/v1/workflows/proposals/generate</c>.
/// </summary>
public sealed record GenerateWorkflowProposalRequest
{
    /// <summary>
    /// Gets the natural-language automation prompt.
    /// </summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>
    /// Gets an optional preferred workflow name.
    /// </summary>
    public string? PreferredWorkflowName { get; init; }

    /// <summary>
    /// Gets an optional maximum step count hint.
    /// </summary>
    public int? MaxSteps { get; init; }
}
