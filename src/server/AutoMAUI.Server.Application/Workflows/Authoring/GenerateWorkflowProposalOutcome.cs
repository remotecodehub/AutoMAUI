using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Represents the outcome of a natural-language workflow proposal generation request.
/// </summary>
public sealed class GenerateWorkflowProposalOutcome
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GenerateWorkflowProposalOutcome"/> class.
    /// </summary>
    private GenerateWorkflowProposalOutcome(
        bool isGenerated,
        WorkflowProposalDraft? proposal,
        InferenceErrorKind? inferenceErrorKind,
        string? errorMessage,
        IReadOnlyList<WorkflowValidationError> validationErrors)
    {
        IsGenerated = isGenerated;
        Proposal = proposal;
        InferenceErrorKind = inferenceErrorKind;
        ErrorMessage = errorMessage;
        ValidationErrors = validationErrors;
    }

    /// <summary>
    /// Gets a value indicating whether a structured proposal draft was parsed from the inference response.
    /// Note that <see cref="Proposal"/> may still contain server validation diagnostics in <see cref="WorkflowProposalDraft.Validation"/>.
    /// </summary>
    public bool IsGenerated { get; }

    /// <summary>
    /// Gets the generated proposal draft when <see cref="IsGenerated"/> is <see langword="true"/>.
    /// </summary>
    public WorkflowProposalDraft? Proposal { get; }

    /// <summary>
    /// Gets the inference error classification when generation failed at the inference boundary.
    /// </summary>
    public InferenceErrorKind? InferenceErrorKind { get; }

    /// <summary>
    /// Gets a safe diagnostic error message when generation failed.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Gets structured validation diagnostics when request validation or model JSON parsing failed.
    /// </summary>
    public IReadOnlyList<WorkflowValidationError> ValidationErrors { get; }

    /// <summary>
    /// Creates an outcome wrapping a generated and independently server-validated proposal draft.
    /// </summary>
    /// <param name="proposal">The generated proposal draft.</param>
    /// <returns>A generated <see cref="GenerateWorkflowProposalOutcome"/>.</returns>
    public static GenerateWorkflowProposalOutcome Generated(WorkflowProposalDraft proposal)
    {
        return new GenerateWorkflowProposalOutcome(true, proposal, null, null, []);
    }

    /// <summary>
    /// Creates an outcome representing an inference provider failure (unavailable, timeout, canceled, malformed response, etc.).
    /// </summary>
    /// <param name="errorKind">The inference failure classification.</param>
    /// <param name="safeMessage">A safe error description.</param>
    /// <param name="validationErrors">Optional structured diagnostics describing why the model output was rejected.</param>
    /// <returns>A failed <see cref="GenerateWorkflowProposalOutcome"/>.</returns>
    public static GenerateWorkflowProposalOutcome InferenceFailed(
        InferenceErrorKind errorKind,
        string safeMessage,
        IReadOnlyList<WorkflowValidationError>? validationErrors = null)
    {
        return new GenerateWorkflowProposalOutcome(false, null, errorKind, safeMessage, validationErrors ?? []);
    }

    /// <summary>
    /// Creates an outcome representing an invalid caller request before calling the inference provider.
    /// </summary>
    /// <param name="message">The summary message.</param>
    /// <param name="errors">The structured validation errors.</param>
    /// <returns>A failed <see cref="GenerateWorkflowProposalOutcome"/>.</returns>
    public static GenerateWorkflowProposalOutcome RequestInvalid(
        string message,
        IReadOnlyList<WorkflowValidationError> errors)
    {
        return new GenerateWorkflowProposalOutcome(false, null, Inference.InferenceErrorKind.Validation, message, errors.ToArray());
    }
}
