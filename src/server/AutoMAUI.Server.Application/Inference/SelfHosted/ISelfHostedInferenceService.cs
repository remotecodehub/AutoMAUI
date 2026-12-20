using AutoMAUI.Server.Application.Common;

namespace AutoMAUI.Server.Application.Inference.SelfHosted;

/// <summary>
/// Application service orchestrating self-hosted OpenAI-compatible inference profiles,
/// encrypted credential storage, automatic single-model discovery, health checks,
/// and dynamic active provider switching without server restart.
/// </summary>
public interface ISelfHostedInferenceService
{
    /// <summary>Lists all configured self-hosted inference profiles without exposing secrets.</summary>
    Task<IReadOnlyList<SelfHostedProfileDto>> ListProfilesAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single self-hosted inference profile without exposing secrets.</summary>
    Task<ApplicationResult<SelfHostedProfileDto>> GetProfileAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a new self-hosted inference profile and stores any supplied API key encrypted in <see cref="Security.ISecretStore"/>.</summary>
    Task<ApplicationResult<SelfHostedProfileDto>> CreateProfileAsync(
        string actorUserId,
        CreateSelfHostedProfileCommand command,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Updates a self-hosted inference profile's URL, settings, and/or write-only encrypted credential.</summary>
    Task<ApplicationResult<SelfHostedProfileDto>> UpdateProfileAsync(
        string actorUserId,
        Guid id,
        UpdateSelfHostedProfileCommand command,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates endpoint reachability, SSRF rules, authentication, and strict single-model discovery via <c>/models</c>.
    /// Accepts automatically only when exactly one usable model is returned.
    /// </summary>
    Task<ApplicationResult<SelfHostedValidationResult>> ValidateAndDiscoverAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Performs a live health check against the self-hosted endpoint.</summary>
    Task<ApplicationResult<SelfHostedHealthResult>> CheckHealthAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>Connects a validated self-hosted profile as the active dynamic inference provider without server restart.</summary>
    Task<ApplicationResult<SelfHostedProfileDto>> ConnectAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Disconnects the specified self-hosted profile without deleting its configuration.</summary>
    Task<ApplicationResult<SelfHostedProfileDto>> DisconnectAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes a self-hosted profile and removes its encrypted credential from <see cref="Security.ISecretStore"/>.</summary>
    Task<ApplicationResult<bool>> DeleteProfileAsync(
        string actorUserId,
        Guid id,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
