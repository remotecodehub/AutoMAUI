using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client contract for <c>/api/v1/inference/self-hosted</c> self-hosted OpenAI-compatible inference profiles.
/// </summary>
public interface ISelfHostedInferenceApiClient
{
    /// <summary>Lists all configured self-hosted inference profiles.</summary>
    Task<ApiResult<SelfHostedProfileListResponse>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single self-hosted inference profile.</summary>
    Task<ApiResult<SelfHostedProfileDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a new self-hosted inference profile with optional write-only encrypted API key.</summary>
    Task<ApiResult<SelfHostedProfileDto>> CreateAsync(CreateSelfHostedProfileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Updates an existing self-hosted inference profile and optionally rotates or clears its API key.</summary>
    Task<ApiResult<SelfHostedProfileDto>> UpdateAsync(Guid id, UpdateSelfHostedProfileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Validates connectivity, authentication, SSRF rules, and strict single-model discovery via <c>/models</c>.</summary>
    Task<ApiResult<SelfHostedValidationResult>> ValidateAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Checks live health for a self-hosted inference profile.</summary>
    Task<ApiResult<SelfHostedHealthResult>> CheckHealthAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Connects a validated self-hosted profile as the active dynamic inference provider.</summary>
    Task<ApiResult<SelfHostedProfileDto>> ConnectAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Disconnects the specified self-hosted profile.</summary>
    Task<ApiResult<SelfHostedProfileDto>> DisconnectAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes a self-hosted profile and its encrypted secret.</summary>
    Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
