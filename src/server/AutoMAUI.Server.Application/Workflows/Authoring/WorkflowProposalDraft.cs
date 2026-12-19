using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Represents a structured, server-validated workflow proposal draft generated from natural language.
/// A proposal is never persisted or executed automatically and requires explicit caller approval.
/// </summary>
/// <param name="ProposalId">An ephemeral identifier correlating this generated proposal draft.</param>
/// <param name="GeneratedAtUtc">The UTC timestamp when the proposal was generated.</param>
/// <param name="ModelId">The inference model identifier reported by the provider, if available.</param>
/// <param name="Name">The proposed workflow name.</param>
/// <param name="Description">The proposed workflow description.</param>
/// <param name="Rationale">The optional explanation provided for the proposed workflow structure.</param>
/// <param name="Steps">The proposed declarative workflow steps using canonical step inputs.</param>
/// <param name="ReferencedManifests">The exact custom manifests and versions referenced by the proposed steps.</param>
/// <param name="Validation">The independent server-side validation outcome and diagnostics.</param>
/// <param name="RequiresExplicitApproval">Always <see langword="true"/>; proposals require explicit approval before persistence.</param>
/// <param name="IsPersisted">Always <see langword="false"/> for a newly generated proposal draft.</param>
/// <param name="IsExecuted">Always <see langword="false"/>; proposal generation never executes workflows.</param>
public sealed record WorkflowProposalDraft(
    Guid ProposalId,
    DateTimeOffset GeneratedAtUtc,
    string? ModelId,
    string Name,
    string Description,
    string? Rationale,
    IReadOnlyList<WorkflowStepInput> Steps,
    IReadOnlyList<WorkflowProposalManifestReference> ReferencedManifests,
    WorkflowValidationResult Validation,
    bool RequiresExplicitApproval = true,
    bool IsPersisted = false,
    bool IsExecuted = false);
