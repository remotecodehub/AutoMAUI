using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client contract for <c>/api/v1/models</c> server-owned GGUF model management endpoints.</summary>
public interface IModelsApiClient
{
    /// <summary>Retrieves current model status via <c>GET /api/v1/models/status</c>.</summary>
    Task<ApiResult<ModelStatusSnapshot>> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Discovers local GGUF model files via <c>GET /api/v1/models/local</c>.</summary>
    Task<ApiResult<IReadOnlyList<LocalModelFileInfo>>> DiscoverLocalAsync(CancellationToken cancellationToken = default);

    /// <summary>Updates model configuration via <c>PUT /api/v1/models/config</c>.</summary>
    Task<ApiResult<ModelStatusSnapshot>> ConfigureAsync(
        ModelConfigurationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Starts or verifies a model download via <c>POST /api/v1/models/download</c>.</summary>
    Task<ApiResult<ModelStatusSnapshot>> StartDownloadAsync(
        ModelDownloadRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Cancels an active download via <c>POST /api/v1/models/download/cancel</c>.</summary>
    Task<ApiResult<ModelStatusSnapshot>> CancelDownloadAsync(CancellationToken cancellationToken = default);
}
