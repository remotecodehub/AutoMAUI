using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Unified application service for manual workflow authoring, live authoring catalog discovery,
/// LLM-assisted natural-language workflow proposals, and explicit proposal approval.
/// </summary>
public interface IWorkflowAuthoringService
{
    /// <summary>
    /// Builds the live authoring catalog from supported built-in Elsa activities and registered, active,
    /// non-deprecated custom action manifests in the current ownership scope.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The live <see cref="WorkflowAuthoringCatalog"/>.</returns>
    Task<WorkflowAuthoringCatalog> GetAuthoringCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a candidate workflow definition against both domain invariants and the unified built-in/custom-manifest
    /// action validator without persisting any changes.
    /// </summary>
    /// <param name="command">The candidate workflow definition.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The combined <see cref="WorkflowValidationResult"/>.</returns>
    Task<WorkflowValidationResult> ValidateDefinitionAsync(
        ValidateWorkflowCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a manually authored workflow definition through the unified validation pipeline and persists it as revision 1.
    /// Does not require an active inference provider.
    /// </summary>
    /// <param name="command">The workflow creation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created workflow or validation/conflict diagnostics.</returns>
    Task<ApplicationResult<WorkflowDefinition>> CreateManualAsync(
        CreateWorkflowCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a manually authored workflow update through the unified validation pipeline and persists a new immutable revision.
    /// Does not require an active inference provider.
    /// </summary>
    /// <param name="command">The workflow update command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated workflow or validation/conflict/not-found diagnostics.</returns>
    Task<ApplicationResult<WorkflowDefinition>> UpdateManualAsync(
        UpdateWorkflowCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Generates a structured, server-validated workflow proposal draft from natural language using the configured inference port.
    /// Never persists or executes the workflow.
    /// </summary>
    /// <param name="command">The natural-language proposal generation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A <see cref="GenerateWorkflowProposalOutcome"/> containing the draft or safe failure diagnostics.</returns>
    Task<GenerateWorkflowProposalOutcome> GenerateProposalAsync(
        GenerateWorkflowProposalCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-validates a draft proposal against the current activity catalog and manifest registry,
    /// and persists it through <see cref="IWorkflowService"/> only when explicitly approved.
    /// Never executes the workflow automatically.
    /// </summary>
    /// <param name="command">The explicit proposal approval command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the persisted workflow or validation/conflict/not-found diagnostics.</returns>
    Task<ApplicationResult<WorkflowDefinition>> ApproveProposalAsync(
        ApproveWorkflowProposalCommand command,
        CancellationToken cancellationToken = default);
}
