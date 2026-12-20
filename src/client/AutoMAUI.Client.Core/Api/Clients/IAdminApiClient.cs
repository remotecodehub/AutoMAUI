using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client contract for Root-only <c>/api/v1/admin</c> operational endpoints.
/// </summary>
public interface IAdminApiClient
{
    /// <summary>Previews or executes a Root-only administrative reset via <c>POST /api/v1/admin/reset</c>.</summary>
    Task<ApiResult<AdminResetReport>> ExecuteResetAsync(
        AdminResetRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Lists allowlisted runtime configuration descriptors via <c>GET /api/v1/admin/config</c>.</summary>
    Task<ApiResult<IReadOnlyList<RuntimeConfigEntryDescriptor>>> GetRuntimeConfigAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Previews proposed runtime configuration changes via <c>POST /api/v1/admin/config/preview</c>.</summary>
    Task<ApiResult<RuntimeConfigPreviewResult>> PreviewRuntimeConfigAsync(
        PreviewRuntimeConfigRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Applies validated runtime configuration overrides via <c>PUT /api/v1/admin/config</c>.</summary>
    Task<ApiResult<RuntimeConfigApplyResult>> ApplyRuntimeConfigAsync(
        ApplyRuntimeConfigRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves host-side restart supervisor status via <c>GET /api/v1/admin/restart/status</c>.</summary>
    Task<ApiResult<ServerRestartStatus>> GetRestartStatusAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Requests a safe authenticated container restart via <c>POST /api/v1/admin/restart</c>.</summary>
    Task<ApiResult<ServerRestartResult>> RequestSafeRestartAsync(
        SafeRestartRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Lists recent secret-free security audit entries via <c>GET /api/v1/admin/audit</c>.</summary>
    Task<ApiResult<IReadOnlyList<SecurityAuditEntryResponse>>> GetRecentAuditAsync(
        int limit = 100,
        CancellationToken cancellationToken = default);
}
