namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response DTO representing a generated, independently server-validated workflow proposal draft.
/// </summary>
/// <param name="ProposalId">Ephemeral correlation identifier for this draft.</param>
/// <param name="GeneratedAtUtc">UTC timestamp when the proposal was generated.</param>
/// <param name="ModelId">Inference model identifier reported by the provider, if any.</param>
/// <param name="Name">Proposed workflow name.</param>
/// <param name="Description">Proposed workflow description.</param>
/// <param name="Rationale">Optional rationale explaining the proposed workflow.</param>
/// <param name="Steps">Proposed canonical workflow steps.</param>
/// <param name="ReferencedManifests">Exact custom manifest identifiers and versions referenced by the proposal.</param>
/// <param name="IsValid">Whether the proposal passed independent server validation.</param>
/// <param name="ValidationErrors">Structured server validation diagnostics.</param>
/// <param name="RequiresExplicitApproval">Always <see langword="true"/>.</param>
/// <param name="IsPersisted">Always <see langword="false"/> on generation.</param>
/// <param name="IsExecuted">Always <see langword="false"/> on generation.</param>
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
