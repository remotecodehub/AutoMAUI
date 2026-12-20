using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client contract for <c>/api/v1/provider-profiles</c> multi-account provider profile endpoints.</summary>
public interface IProviderProfilesApiClient
{
    /// <summary>Lists configured provider profiles via <c>GET /api/v1/provider-profiles</c>.</summary>
    Task<ApiResult<ProviderProfileListResponse>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single provider profile via <c>GET /api/v1/provider-profiles/{id}</c>.</summary>
    Task<ApiResult<ProviderAccountProfileResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a new provider profile via <c>POST /api/v1/provider-profiles</c>.</summary>
    Task<ApiResult<ProviderAccountProfileResponse>> CreateAsync(
        CreateProviderProfileRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Updates an existing provider profile via <c>PUT /api/v1/provider-profiles/{id}</c>.</summary>
    Task<ApiResult<ProviderAccountProfileResponse>> UpdateAsync(
        Guid id,
        UpdateProviderProfileRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Sets the specified enabled profile as default for its provider via <c>POST /api/v1/provider-profiles/{id}/set-default</c>.</summary>
    Task<ApiResult<ProviderAccountProfileResponse>> SetDefaultAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Explicitly validates a profile and its runtime secret reference via <c>POST /api/v1/provider-profiles/{id}/validate</c>.</summary>
    Task<ApiResult<ProviderProfileValidationResult>> ValidateAsync(
        Guid id,
        bool verifyWithProvider = false,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes a provider profile via <c>DELETE /api/v1/provider-profiles/{id}</c>.</summary>
    Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
