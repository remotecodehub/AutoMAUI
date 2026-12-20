namespace AutoMAUI.Server.Domain.Inference;

/// <summary>
/// Dependency-free domain aggregate representing a user-configured self-hosted OpenAI-compatible inference endpoint.
/// Stores strictly non-secret metadata and a reference to the encrypted secret store; never stores plaintext API keys.
/// </summary>
public sealed class SelfHostedInferenceProfile
{
    /// <summary>Maximum allowed display name length.</summary>
    public const int MaxNameLength = 128;

    /// <summary>Maximum allowed base URL length.</summary>
    public const int MaxBaseUrlLength = 512;

    /// <summary>Initializes a new instance of <see cref="SelfHostedInferenceProfile"/>.</summary>
    private SelfHostedInferenceProfile(
        Guid id,
        string name,
        SelfHostedBackendKind backendKind,
        string baseUrl,
        bool allowPrivateNetwork,
        bool requiresApiKey,
        string? secretReference,
        string? discoveredModelId,
        SelfHostedProfileStatus status,
        bool isActive,
        DateTimeOffset? lastValidatedAtUtc,
        DateTimeOffset? lastHealthCheckAtUtc,
        string? lastErrorCode,
        string? lastErrorMessage,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        Name = name;
        BackendKind = backendKind;
        BaseUrl = baseUrl;
        AllowPrivateNetwork = allowPrivateNetwork;
        RequiresApiKey = requiresApiKey;
        SecretReference = secretReference;
        DiscoveredModelId = discoveredModelId;
        Status = status;
        IsActive = isActive;
        LastValidatedAtUtc = lastValidatedAtUtc;
        LastHealthCheckAtUtc = lastHealthCheckAtUtc;
        LastErrorCode = lastErrorCode;
        LastErrorMessage = lastErrorMessage;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>Gets the unique profile identifier.</summary>
    public Guid Id { get; }

    /// <summary>Gets the user-friendly profile name.</summary>
    public string Name { get; private set; }

    /// <summary>Gets the self-hosted server family.</summary>
    public SelfHostedBackendKind BackendKind { get; private set; }

    /// <summary>Gets the normalized base URL of the OpenAI-compatible endpoint.</summary>
    public string BaseUrl { get; private set; }

    /// <summary>Gets whether private/LAN/loopback network destinations are explicitly authorized for this profile.</summary>
    public bool AllowPrivateNetwork { get; private set; }

    /// <summary>Gets whether an API key is required for this endpoint.</summary>
    public bool RequiresApiKey { get; private set; }

    /// <summary>Gets the optional encrypted secret store reference (e.g. <c>secret:selfhosted.&lt;id&gt;</c>).</summary>
    public string? SecretReference { get; private set; }

    /// <summary>
    /// Gets the read-only model identifier discovered automatically from <c>/models</c>.
    /// Only populated when the endpoint exposes exactly one usable model.
    /// </summary>
    public string? DiscoveredModelId { get; private set; }

    /// <summary>Gets the current validation and connection status.</summary>
    public SelfHostedProfileStatus Status { get; private set; }

    /// <summary>Gets whether this profile is currently connected as the active dynamic inference provider.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Gets the UTC timestamp of the last validation check.</summary>
    public DateTimeOffset? LastValidatedAtUtc { get; private set; }

    /// <summary>Gets the UTC timestamp of the last health check.</summary>
    public DateTimeOffset? LastHealthCheckAtUtc { get; private set; }

    /// <summary>Gets the last stable machine-readable error code, if any.</summary>
    public string? LastErrorCode { get; private set; }

    /// <summary>Gets the last secret-free diagnostic error message, if any.</summary>
    public string? LastErrorMessage { get; private set; }

    /// <summary>Gets the UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>Gets the UTC last-updated timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Gets whether this profile has passed validation and holds a discovered read-only model identifier.</summary>
    public bool CanConnect =>
        Status is SelfHostedProfileStatus.Valid or SelfHostedProfileStatus.Connected &&
        !string.IsNullOrWhiteSpace(DiscoveredModelId);

    /// <summary>Creates a new unvalidated self-hosted inference profile.</summary>
    public static SelfHostedInferenceProfile Create(
        string name,
        SelfHostedBackendKind backendKind,
        string baseUrl,
        bool allowPrivateNetwork,
        bool requiresApiKey,
        string? secretReference,
        DateTimeOffset utcNow)
    {
        var normalizedName = ValidateName(name);
        var normalizedUrl = NormalizeBaseUrl(baseUrl);

        return new SelfHostedInferenceProfile(
            id: Guid.NewGuid(),
            name: normalizedName,
            backendKind: backendKind,
            baseUrl: normalizedUrl,
            allowPrivateNetwork: allowPrivateNetwork,
            requiresApiKey: requiresApiKey,
            secretReference: string.IsNullOrWhiteSpace(secretReference) ? null : secretReference.Trim(),
            discoveredModelId: null,
            status: SelfHostedProfileStatus.Unvalidated,
            isActive: false,
            lastValidatedAtUtc: null,
            lastHealthCheckAtUtc: null,
            lastErrorCode: null,
            lastErrorMessage: null,
            createdAtUtc: utcNow,
            updatedAtUtc: utcNow);
    }

    /// <summary>Rehydrates a persisted profile from storage.</summary>
    public static SelfHostedInferenceProfile Rehydrate(
        Guid id,
        string name,
        SelfHostedBackendKind backendKind,
        string baseUrl,
        bool allowPrivateNetwork,
        bool requiresApiKey,
        string? secretReference,
        string? discoveredModelId,
        SelfHostedProfileStatus status,
        bool isActive,
        DateTimeOffset? lastValidatedAtUtc,
        DateTimeOffset? lastHealthCheckAtUtc,
        string? lastErrorCode,
        string? lastErrorMessage,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        return new SelfHostedInferenceProfile(
            id,
            name,
            backendKind,
            baseUrl,
            allowPrivateNetwork,
            requiresApiKey,
            secretReference,
            discoveredModelId,
            status,
            isActive,
            lastValidatedAtUtc,
            lastHealthCheckAtUtc,
            lastErrorCode,
            lastErrorMessage,
            createdAtUtc,
            updatedAtUtc);
    }

    /// <summary>
    /// Updates profile configuration. When connection-affecting properties change (URL, private-network flag,
    /// API key requirement, or credential rotation), resets validation state and disconnects so re-validation is enforced.
    /// </summary>
    public void UpdateConfiguration(
        string name,
        SelfHostedBackendKind backendKind,
        string baseUrl,
        bool allowPrivateNetwork,
        bool requiresApiKey,
        string? secretReference,
        bool credentialsChanged,
        DateTimeOffset utcNow)
    {
        var normalizedName = ValidateName(name);
        var normalizedUrl = NormalizeBaseUrl(baseUrl);
        var normalizedSecretRef = string.IsNullOrWhiteSpace(secretReference) ? null : secretReference.Trim();

        var endpointChanged =
            !string.Equals(BaseUrl, normalizedUrl, StringComparison.OrdinalIgnoreCase) ||
            AllowPrivateNetwork != allowPrivateNetwork ||
            RequiresApiKey != requiresApiKey ||
            !string.Equals(SecretReference, normalizedSecretRef, StringComparison.Ordinal) ||
            credentialsChanged;

        Name = normalizedName;
        BackendKind = backendKind;
        BaseUrl = normalizedUrl;
        AllowPrivateNetwork = allowPrivateNetwork;
        RequiresApiKey = requiresApiKey;
        SecretReference = normalizedSecretRef;
        UpdatedAtUtc = utcNow;

        if (endpointChanged)
        {
            DiscoveredModelId = null;
            Status = SelfHostedProfileStatus.Unvalidated;
            IsActive = false;
            LastErrorCode = null;
            LastErrorMessage = null;
        }
    }

    /// <summary>Records successful validation and single-model automatic discovery.</summary>
    public void RecordValidationSuccess(string discoveredModelId, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(discoveredModelId))
        {
            throw new ArgumentException("Discovered model ID is required.", nameof(discoveredModelId));
        }

        DiscoveredModelId = discoveredModelId.Trim();
        Status = IsActive ? SelfHostedProfileStatus.Connected : SelfHostedProfileStatus.Valid;
        LastValidatedAtUtc = utcNow;
        LastHealthCheckAtUtc = utcNow;
        LastErrorCode = null;
        LastErrorMessage = null;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Records a validation or model-discovery failure and ensures unvalidated profiles cannot remain active.</summary>
    public void RecordValidationFailure(
        SelfHostedProfileStatus failureStatus,
        string errorCode,
        string safeMessage,
        DateTimeOffset utcNow)
    {
        DiscoveredModelId = null;
        Status = failureStatus;
        IsActive = false;
        LastValidatedAtUtc = utcNow;
        LastHealthCheckAtUtc = utcNow;
        LastErrorCode = errorCode;
        LastErrorMessage = safeMessage;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Marks this validated profile as the active connected dynamic inference provider.</summary>
    public void MarkConnected(DateTimeOffset utcNow)
    {
        if (!CanConnect)
        {
            throw new InvalidOperationException("Cannot connect a self-hosted profile that has not passed validation and single-model discovery.");
        }

        IsActive = true;
        Status = SelfHostedProfileStatus.Connected;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Disconnects this profile without deleting its configuration or discovered model.</summary>
    public void MarkDisconnected(DateTimeOffset utcNow)
    {
        IsActive = false;
        if (Status == SelfHostedProfileStatus.Connected)
        {
            Status = !string.IsNullOrWhiteSpace(DiscoveredModelId)
                ? SelfHostedProfileStatus.Valid
                : SelfHostedProfileStatus.Unvalidated;
        }

        UpdatedAtUtc = utcNow;
    }

    /// <summary>Updates health check timestamp and status without altering credentials.</summary>
    public void RecordHealthCheck(
        bool isHealthy,
        string? discoveredModelId,
        SelfHostedProfileStatus failureStatus,
        string? errorCode,
        string? safeMessage,
        DateTimeOffset utcNow)
    {
        LastHealthCheckAtUtc = utcNow;
        UpdatedAtUtc = utcNow;

        if (isHealthy)
        {
            if (!string.IsNullOrWhiteSpace(discoveredModelId))
            {
                DiscoveredModelId = discoveredModelId.Trim();
            }

            Status = IsActive ? SelfHostedProfileStatus.Connected : SelfHostedProfileStatus.Valid;
            LastErrorCode = null;
            LastErrorMessage = null;
        }
        else
        {
            Status = failureStatus;
            LastErrorCode = errorCode;
            LastErrorMessage = safeMessage;
        }
    }

    /// <summary>Validates and trims a profile name.</summary>
    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Profile name is required.", nameof(name));
        }

        var trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
        {
            throw new ArgumentException($"Profile name must not exceed {MaxNameLength} characters.", nameof(name));
        }

        return trimmed;
    }

    /// <summary>Validates and normalizes an absolute HTTP/HTTPS base URL.</summary>
    private static string NormalizeBaseUrl(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new ArgumentException("Base URL is required.", nameof(baseUrl));
        }

        var trimmed = baseUrl.Trim().TrimEnd('/');
        if (trimmed.Length > MaxBaseUrlLength)
        {
            throw new ArgumentException($"Base URL must not exceed {MaxBaseUrlLength} characters.", nameof(baseUrl));
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Base URL must be an absolute HTTP or HTTPS URI.", nameof(baseUrl));
        }

        return trimmed;
    }
}
