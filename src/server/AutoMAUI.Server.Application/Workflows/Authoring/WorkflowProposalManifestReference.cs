namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Identifies a specific custom action manifest and exact version referenced by a workflow proposal.
/// </summary>
/// <param name="ManifestId">The stable custom manifest identifier.</param>
/// <param name="Version">The exact SemVer 2.0.0 manifest version.</param>
public sealed record WorkflowProposalManifestReference(
    string ManifestId,
    string Version);
