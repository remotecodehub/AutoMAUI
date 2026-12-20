using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret metadata describing an encrypted secret stored in the centralized AutoMAUI Secret Store.
/// Never contains the plaintext or encrypted secret value.
/// </summary>
/// <param name="Reference">Stable secret reference identifier (for example, <c>secret:colab.personal</c>).</param>
/// <param name="Provider">Optional compute provider associated with this secret.</param>
/// <param name="Category">Logical secret category (for example, <c>ProviderCredential</c>, <c>HuggingFace</c>, <c>Tunnel</c>).</param>
/// <param name="Description">Optional non-secret human-readable description.</param>
/// <param name="KeyVersion">Monotonically increasing rotation version number.</param>
/// <param name="CreatedAtUtc">UTC creation timestamp.</param>
/// <param name="UpdatedAtUtc">UTC last update timestamp.</param>
/// <param name="LastRotatedAtUtc">Optional UTC timestamp of the most recent value rotation.</param>
public sealed record SecretMetadata(
    string Reference,
    ComputeProviderKind? Provider,
    string Category,
    string? Description,
    int KeyVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? LastRotatedAtUtc);
