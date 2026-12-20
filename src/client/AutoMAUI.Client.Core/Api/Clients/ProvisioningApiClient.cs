using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server <c>/api/v1/provision</c> endpoints.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class ProvisioningApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IProvisioningApiClient
{
    /// <summary>
    /// Header name carrying the bootstrap administrative key for opt-in development secret configuration.
    /// </summary>
    public const string AdminKeyHeaderName = "X-AutoMAUI-Admin-Key";

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<ComputeProviderCapabilityMetadata>>> ListProvidersAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<ComputeProviderCapabilityMetadata>>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/providers",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> ProvisionAsync(
        ProvisionInferenceRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ProvisionInferenceRequest, ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/provision",
            request,
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 900)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListInstancesAsync(
        bool includeArchived = false,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<ProvisionedInstanceResponse>>(
            httpClient,
            options,
            HttpMethod.Get,
            includeArchived ? "api/v1/provision/instances?includeArchived=true" : "api/v1/provision/instances",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListActiveInstancesAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<ProvisionedInstanceResponse>>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/instances/active",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> GetInstanceAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/v1/provision/instances/{instanceId:D}",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ColabNotebookStatusResponse>> GetColabStatusAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ColabNotebookStatusResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/v1/provision/instances/{instanceId:D}/colab",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<CurrentInferenceEndpointResponse>> GetCurrentEndpointAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<CurrentInferenceEndpointResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/endpoint",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AggregateInferenceHealthReport>> CheckHealthAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<AggregateInferenceHealthReport>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/health",
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 30)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AggregateInferenceHealthReport>> GetLatestHealthAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<AggregateInferenceHealthReport>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/health/latest",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<InferenceInstanceHealthReport>> CheckInstanceHealthAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<InferenceInstanceHealthReport>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/v1/provision/instances/{instanceId:D}/health",
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 30)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> TerminateAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/v1/provision/instances/{instanceId:D}/terminate",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> RetryAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/v1/provision/instances/{instanceId:D}/retry",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> RefreshEndpointAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/v1/provision/instances/{instanceId:D}/refresh-endpoint",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> ConnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/v1/provision/instances/{instanceId:D}/connect",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProvisionedInstanceResponse>> DisconnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProvisionedInstanceResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/v1/provision/instances/{instanceId:D}/disconnect",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ArchiveInstanceResult>> ArchiveAsync(
        Guid instanceId,
        bool forceLocalRemoval = false,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ArchiveInstanceResult>(
            httpClient,
            options,
            HttpMethod.Post,
            forceLocalRemoval
                ? $"api/v1/provision/instances/{instanceId:D}/archive?forceLocalRemoval=true"
                : $"api/v1/provision/instances/{instanceId:D}/archive",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ReconcileInstancesReport>> ReconcileAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ReconcileInstancesReport>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/provision/reconcile",
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 30)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AdminConfigurationStatusResponse>> GetAdminConfigurationStatusAsync(
        string adminKey,
        CancellationToken cancellationToken = default)
    {
        var headers = BuildAdminHeaders(adminKey);
        return ServerApiHttpExecutor.SendAsync<AdminConfigurationStatusResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/provision/admin/config",
            options.RequestTimeout,
            cancellationToken,
            headers);
    }

    /// <inheritdoc />
    public Task<ApiResult<AdminConfigurationStatusResponse>> UpdateAdminConfigurationAsync(
        string adminKey,
        UpdateAdminConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        var headers = BuildAdminHeaders(adminKey);
        return ServerApiHttpExecutor.SendJsonAsync<UpdateAdminConfigurationRequest, AdminConfigurationStatusResponse>(
            httpClient,
            options,
            HttpMethod.Put,
            "api/v1/provision/admin/config",
            request,
            options.RequestTimeout,
            cancellationToken,
            headers);
    }

    /// <summary>
    /// Constructs the administrative authorization header dictionary when a key is supplied.
    /// </summary>
    /// <param name="adminKey">The bootstrap administrative key.</param>
    /// <returns>A header dictionary or <see langword="null"/> when empty.</returns>
    private static IReadOnlyDictionary<string, string>? BuildAdminHeaders(string? adminKey) =>
        string.IsNullOrWhiteSpace(adminKey)
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AdminKeyHeaderName] = adminKey.Trim()
            };
}
