namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response DTO identifying a custom manifest and exact version referenced by a proposal.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The exact SemVer 2.0.0 version.</param>
public sealed record WorkflowProposalManifestReferenceResponse(
    string ManifestId,
    string Version);
