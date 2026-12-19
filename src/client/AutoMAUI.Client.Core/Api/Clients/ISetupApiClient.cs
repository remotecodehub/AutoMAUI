using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client contract for <c>/api/v1/setup</c> progressive setup readiness endpoints.</summary>
public interface ISetupApiClient
{
    /// <summary>Retrieves the Server progressive setup checklist via <c>GET /api/v1/setup/status</c>.</summary>
    Task<ApiResult<SetupStatusReport>> GetStatusAsync(CancellationToken cancellationToken = default);
}
