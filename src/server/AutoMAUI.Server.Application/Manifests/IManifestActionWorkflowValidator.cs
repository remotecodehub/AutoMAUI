using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Manifests;

/// <summary>
/// Validates workflow steps that reference registered custom action manifests and enforces execution readiness gates.
/// </summary>
public interface IManifestActionWorkflowValidator
{
    /// <summary>
    /// Validates workflow steps against built-in activities and registered custom action manifests.
    /// </summary>
    /// <param name="steps">The workflow steps to validate.</param>
    /// <param name="requireExecutionReadiness">
    /// When <see langword="true"/>, also enforces package installation, authorized execution adapter, and server execution policy gates.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any manifest, parameter, compatibility, or policy violations.</returns>
    Task<WorkflowValidationResult> ValidateStepsAsync(
        IReadOnlyList<WorkflowStep> steps,
        bool requireExecutionReadiness,
        CancellationToken cancellationToken = default);
}
