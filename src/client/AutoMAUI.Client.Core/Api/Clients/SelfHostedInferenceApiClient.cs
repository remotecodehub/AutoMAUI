using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server <c>/api/v1/inference/self-hosted</c> endpoints.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class SelfHostedInferenceApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : ISelfHostedInferenceApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileListResponse>> ListAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedProfileListResponse>(
            httpClient, options, HttpMethod.Get, "api/v1/inference/self-hosted", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileDto>> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedProfileDto>(
            httpClient, options, HttpMethod.Get, $"api/v1/inference/self-hosted/{id:D}", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileDto>> CreateAsync(
        CreateSelfHostedProfileRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<CreateSelfHostedProfileRequest, SelfHostedProfileDto>(
            httpClient, options, HttpMethod.Post, "api/v1/inference/self-hosted", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileDto>> UpdateAsync(
        Guid id,
        UpdateSelfHostedProfileRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<UpdateSelfHostedProfileRequest, SelfHostedProfileDto>(
            httpClient, options, HttpMethod.Put, $"api/v1/inference/self-hosted/{id:D}", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedValidationResult>> ValidateAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedValidationResult>(
            httpClient, options, HttpMethod.Post, $"api/v1/inference/self-hosted/{id:D}/validate",
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 30)), cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedHealthResult>> CheckHealthAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedHealthResult>(
            httpClient, options, HttpMethod.Get, $"api/v1/inference/self-hosted/{id:D}/health",
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 30)), cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileDto>> ConnectAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedProfileDto>(
            httpClient, options, HttpMethod.Post, $"api/v1/inference/self-hosted/{id:D}/connect", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SelfHostedProfileDto>> DisconnectAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelfHostedProfileDto>(
            httpClient, options, HttpMethod.Post, $"api/v1/inference/self-hosted/{id:D}/disconnect", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendNoContentAsync(
            httpClient, options, HttpMethod.Delete, $"api/v1/inference/self-hosted/{id:D}", options.RequestTimeout, cancellationToken);
}
