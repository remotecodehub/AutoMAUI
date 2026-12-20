using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for Root-only AutoMAUI Server <c>/api/v1/admin</c> endpoints.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class AdminApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IAdminApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<AdminResetReport>> ExecuteResetAsync(
        AdminResetRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<AdminResetRequest, AdminResetReport>(
            httpClient, options, HttpMethod.Post, "api/v1/admin/reset", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<RuntimeConfigEntryDescriptor>>> GetRuntimeConfigAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<RuntimeConfigEntryDescriptor>>(
            httpClient, options, HttpMethod.Get, "api/v1/admin/config", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<RuntimeConfigPreviewResult>> PreviewRuntimeConfigAsync(
        PreviewRuntimeConfigRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<PreviewRuntimeConfigRequest, RuntimeConfigPreviewResult>(
            httpClient, options, HttpMethod.Post, "api/v1/admin/config/preview", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<RuntimeConfigApplyResult>> ApplyRuntimeConfigAsync(
        ApplyRuntimeConfigRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ApplyRuntimeConfigRequest, RuntimeConfigApplyResult>(
            httpClient, options, HttpMethod.Put, "api/v1/admin/config", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ServerRestartStatus>> GetRestartStatusAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ServerRestartStatus>(
            httpClient, options, HttpMethod.Get, "api/v1/admin/restart/status", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ServerRestartResult>> RequestSafeRestartAsync(
        SafeRestartRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<SafeRestartRequest, ServerRestartResult>(
            httpClient, options, HttpMethod.Post, "api/v1/admin/restart", request,
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 60)), cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<SecurityAuditEntryResponse>>> GetRecentAuditAsync(
        int limit = 100,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<SecurityAuditEntryResponse>>(
            httpClient, options, HttpMethod.Get, $"api/v1/admin/audit?limit={Math.Clamp(limit, 1, 250)}", options.RequestTimeout, cancellationToken);
}
