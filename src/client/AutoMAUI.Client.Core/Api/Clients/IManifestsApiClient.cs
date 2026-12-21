using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Reads registered custom action manifests using the Server registry contract.</summary>
public interface IManifestsApiClient
{
    /// <summary>Lists a page of registered manifests.</summary>
    Task<ApiResult<RegisteredManifestPage>> ListAsync(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    /// <summary>Retrieves a registered manifest and its latest immutable version.</summary>
    Task<ApiResult<RegisteredManifestDetail>> GetAsync(string manifestId, CancellationToken cancellationToken = default);
    /// <summary>Retrieves Server-reported package and execution availability.</summary>
    Task<ApiResult<RegisteredManifestAvailability>> GetAvailabilityAsync(string manifestId, CancellationToken cancellationToken = default);
    /// <summary>Validates a raw manifest payload through authoritative Server validation.</summary>
    Task<ApiResult<RegisteredManifestValidationResponse>> ValidateAsync(string rawManifestJson, CancellationToken cancellationToken = default);
}
