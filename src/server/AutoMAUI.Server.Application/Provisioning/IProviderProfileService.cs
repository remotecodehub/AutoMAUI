using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning;

/// <summary>
/// Application service managing multi-account provider profiles with explicit selection, validation, and audit logging.
/// Never performs automatic account rotation, fallback, or quota aggregation.
/// </summary>
public interface IProviderProfileService
{
    /// <summary>
    /// Creates a new provider account profile.
    /// </summary>
    Task<ApplicationResult<ProviderAccountProfile>> CreateAsync(
        string actorUserId,
        ComputeProviderKind provider,
        string name,
        string? accountLabel,
        string? secretReference,
        string? providerMetadataJson,
        bool isDefault,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists configured provider account profiles, optionally filtered by provider.
    /// </summary>
    Task<IReadOnlyList<ProviderAccountProfile>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single provider account profile by identifier.
    /// </summary>
    Task<ApplicationResult<ProviderAccountProfile>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing provider account profile.
    /// </summary>
    Task<ApplicationResult<ProviderAccountProfile>> UpdateAsync(
        string actorUserId,
        Guid id,
        string name,
        string? accountLabel,
        string? secretReference,
        string? providerMetadataJson,
        bool isDefault,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the specified profile as the explicit default for its provider.
    /// </summary>
    Task<ApplicationResult<ProviderAccountProfile>> SetDefaultAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Explicitly validates a profile's configuration, credential payload format, and (when <paramref name="verifyWithProvider"/> is true)
    /// live authorization against the provider without leaking secret values.
    /// </summary>
    Task<ApplicationResult<ProviderProfileValidationResult>> ValidateAsync(
        Guid id,
        bool verifyWithProvider = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a provider account profile while preserving historical provisioning operation records and without terminating cloud resources.
    /// </summary>
    Task<ApplicationResult<bool>> DeleteAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
