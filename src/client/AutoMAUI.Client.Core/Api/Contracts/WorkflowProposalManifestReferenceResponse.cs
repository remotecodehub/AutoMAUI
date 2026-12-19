namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// References a registered custom action manifest used by a generated workflow proposal.
/// </summary>
/// <param name="ManifestId">The manifest identifier.</param>
/// <param name="Version">The exact semantic version referenced.</param>
public sealed record WorkflowProposalManifestReferenceResponse(string ManifestId, string Version);
