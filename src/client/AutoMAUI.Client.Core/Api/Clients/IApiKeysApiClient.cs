using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client contract for <c>/api/v1/api-keys</c> scoped API key management endpoints.</summary>
public interface IApiKeysApiClient
{
    /// <summary>Lists selectable permission scopes via <c>GET /api/v1/api-keys/permissions</c>.</summary>
    Task<ApiResult<SelectablePermissionsResponse>> ListSelectablePermissionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists non-secret API key metadata via <c>GET /api/v1/api-keys</c>.</summary>
    Task<ApiResult<ApiKeyListResponse>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a new scoped API key via <c>POST /api/v1/api-keys</c>, returning the plaintext key once.</summary>
    Task<ApiResult<ApiKeyCreationResult>> CreateAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default);

    /// <summary>Revokes an API key immediately via <c>DELETE /api/v1/api-keys/{id}</c>.</summary>
    Task<ApiResult<ApiKeyMetadata>> RevokeAsync(Guid id, CancellationToken cancellationToken = default);
}
