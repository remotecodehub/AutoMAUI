using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Non-secret validation result for a configured <see cref="ProviderAccountProfile"/>.
/// </summary>
/// <param name="ProfileId">The validated profile identifier.</param>
/// <param name="Provider">The compute provider.</param>
/// <param name="Name">The profile display name.</param>
/// <param name="IsValid">True when the profile configuration and secret reference are valid and usable.</param>
/// <param name="SecretReferencePresent">True when the referenced secret resolves to a non-empty value at runtime.</param>
/// <param name="DiagnosticMessage">Safe non-secret diagnostic message.</param>
/// <param name="ValidatedAtUtc">UTC timestamp of validation.</param>
public sealed record ProviderProfileValidationResult(
    Guid ProfileId,
    ComputeProviderKind Provider,
    string Name,
    bool IsValid,
    bool SecretReferencePresent,
    string DiagnosticMessage,
    DateTimeOffset ValidatedAtUtc);
