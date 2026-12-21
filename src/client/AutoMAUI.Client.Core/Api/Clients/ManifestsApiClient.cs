using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using System.Text.Json;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed reader for the Server's <c>/api/v1/manifests</c> registry API.</summary>
/// <param name="httpClient">The authenticated Server HTTP client.</param>
/// <param name="options">The Server API options.</param>
public sealed class ManifestsApiClient(HttpClient httpClient, ServerApiOptions options) : IManifestsApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<RegisteredManifestPage>> ListAsync(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<RegisteredManifestPage>(httpClient, options, HttpMethod.Get,
            $"api/v1/manifests?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 100)}", options.RequestTimeout, cancellationToken);
    /// <inheritdoc />
    public Task<ApiResult<RegisteredManifestDetail>> GetAsync(string manifestId, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<RegisteredManifestDetail>(httpClient, options, HttpMethod.Get,
            $"api/v1/manifests/{Uri.EscapeDataString(manifestId)}", options.RequestTimeout, cancellationToken);
    /// <inheritdoc />
    public Task<ApiResult<RegisteredManifestAvailability>> GetAvailabilityAsync(string manifestId, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<RegisteredManifestAvailability>(httpClient, options, HttpMethod.Get,
            $"api/v1/manifests/{Uri.EscapeDataString(manifestId)}/availability", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<RegisteredManifestValidationResponse>> ValidateAsync(string rawManifestJson, CancellationToken cancellationToken = default)
    {
        try
        {
            using var document = JsonDocument.Parse(rawManifestJson, new JsonDocumentOptions { MaxDepth = 32 });
            return ServerApiHttpExecutor.SendJsonAsync<JsonElement, RegisteredManifestValidationResponse>(httpClient, options, HttpMethod.Post,
                "api/v1/manifests/validate", document.RootElement.Clone(), options.RequestTimeout, cancellationToken);
        }
        catch (JsonException)
        {
            return Task.FromResult(ApiResult<RegisteredManifestValidationResponse>.Failure(new ApiError(ApiErrorKind.Validation, "Manifest must be valid JSON before Server validation.")));
        }
    }
}
