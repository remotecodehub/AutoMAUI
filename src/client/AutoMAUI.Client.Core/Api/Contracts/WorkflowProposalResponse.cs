namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP response payload returned by <c>POST /api/v1/workflows/proposals/generate</c>.
/// </summary>
/// <param name="ProposalId">Unique identifier of the unpersisted draft proposal.</param>
/// <param name="GeneratedAtUtc">UTC timestamp when the proposal was generated.</param>
/// <param name="ModelId">Identifier of the model that produced the proposal.</param>
/// <param name="Name">Proposed workflow name.</param>
/// <param name="Description">Proposed workflow description.</param>
/// <param name="Rationale">Optional model rationale explaining the proposed steps.</param>
/// <param name="Steps">Proposed declarative steps.</param>
/// <param name="ReferencedManifests">Custom manifests referenced by the proposal.</param>
/// <param name="IsValid">Whether the proposal passed server validation.</param>
/// <param name="ValidationErrors">Any validation diagnostics reported by the server.</param>
/// <param name="RequiresExplicitApproval">Indicates whether explicit user approval is required before persistence.</param>
/// <param name="IsPersisted">Indicates whether the proposal has been persisted (always false on generation).</param>
/// <param name="IsExecuted">Indicates whether the proposal has been executed (always false on generation).</param>
public sealed record WorkflowProposalResponse(
    Guid ProposalId,
    DateTimeOffset GeneratedAtUtc,
    string? ModelId,
    string Name,
    string Description,
    string? Rationale,
    IReadOnlyList<WorkflowStepDto> Steps,
    IReadOnlyList<WorkflowProposalManifestReferenceResponse> ReferencedManifests,
    bool IsValid,
    IReadOnlyList<WorkflowValidationErrorResponse> ValidationErrors,
    bool RequiresExplicitApproval,
    bool IsPersisted,
    bool IsExecuted);
