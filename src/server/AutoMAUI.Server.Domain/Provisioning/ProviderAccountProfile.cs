namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Represents one independently configured compute provider account profile (e.g. "Colab Personal", "RunPod Secondary").
/// Stores only non-secret configuration and a secret reference key — never plaintext credentials.
/// Profiles support explicit selection and per-provider defaults without automatic rotation or fallback.
/// </summary>
public sealed class ProviderAccountProfile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProviderAccountProfile"/> class.
    /// </summary>
    private ProviderAccountProfile(
        Guid id,
        ComputeProviderKind provider,
        string displayName,
        string? accountIdentifier,
        bool isEnabled,
        bool isDefault,
        string nonSecretConfigJson,
        string secretReference,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? lastUsedAtUtc)
    {
        Id = id;
        Provider = provider;
        DisplayName = displayName;
        AccountIdentifier = accountIdentifier;
        IsEnabled = isEnabled;
        IsDefault = isDefault;
        NonSecretConfigJson = nonSecretConfigJson;
        SecretReference = secretReference;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        LastUsedAtUtc = lastUsedAtUtc;
    }

    /// <summary>
    /// Gets the stable profile identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the compute provider kind bound to this profile.
    /// </summary>
    public ComputeProviderKind Provider { get; }

    /// <summary>
    /// Gets the human-readable display name (e.g. "Colab Personal", "RunPod Secondary").
    /// </summary>
    public string DisplayName { get; private set; }

    /// <summary>
    /// Gets the optional non-secret account identifier or username (e.g. Kaggle username or Colab label).
    /// </summary>
    public string? AccountIdentifier { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this profile is enabled for explicit provisioning selection.
    /// </summary>
    public bool IsEnabled { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this profile is the default profile for its <see cref="Provider"/>.
    /// </summary>
    public bool IsDefault { get; private set; }

    /// <summary>
    /// Gets serialized non-secret provider-specific configuration JSON (e.g. default GPU, region, SSH key name, kernel slug).
    /// </summary>
    public string NonSecretConfigJson { get; private set; }

    /// <summary>
    /// Gets the environment-backed secret reference key (e.g. <c>env:RUNPOD_API_KEY</c> or <c>env:COLAB_PERSONAL_AUTH_B64</c>).
    /// Never stores raw secret values.
    /// </summary>
    public string SecretReference { get; private set; }

    /// <summary>
    /// Gets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC last-updated timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when this profile was last bound to a provisioning operation.
    /// </summary>
    public DateTimeOffset? LastUsedAtUtc { get; private set; }

    /// <summary>
    /// Creates a new validated <see cref="ProviderAccountProfile"/>.
    /// </summary>
    public static ProviderAccountProfile Create(
        ComputeProviderKind provider,
        string displayName,
        string? accountIdentifier,
        bool isEnabled,
        bool isDefault,
        string? nonSecretConfigJson,
        string secretReference,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ProvisioningDomainException("Provider profile display name is required.");
        }

        if (string.IsNullOrWhiteSpace(secretReference))
        {
            throw new ProvisioningDomainException("Provider profile secret reference is required (e.g. 'env:RUNPOD_API_KEY').");
        }

        return new ProviderAccountProfile(
            Guid.NewGuid(),
            provider,
            displayName.Trim(),
            string.IsNullOrWhiteSpace(accountIdentifier) ? null : accountIdentifier.Trim(),
            isEnabled,
            isDefault,
            string.IsNullOrWhiteSpace(nonSecretConfigJson) ? "{}" : nonSecretConfigJson.Trim(),
            secretReference.Trim(),
            utcNow,
            utcNow,
            lastUsedAtUtc: null);
    }

    /// <summary>
    /// Rehydrates a persisted profile from storage.
    /// </summary>
    public static ProviderAccountProfile Rehydrate(
        Guid id,
        ComputeProviderKind provider,
        string displayName,
        string? accountIdentifier,
        bool isEnabled,
        bool isDefault,
        string nonSecretConfigJson,
        string secretReference,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? lastUsedAtUtc)
    {
        return new ProviderAccountProfile(
            id,
            provider,
            displayName,
            accountIdentifier,
            isEnabled,
            isDefault,
            nonSecretConfigJson,
            secretReference,
            createdAtUtc,
            updatedAtUtc,
            lastUsedAtUtc);
    }

    /// <summary>
    /// Updates mutable non-secret metadata and secret reference.
    /// </summary>
    public void Update(
        string displayName,
        string? accountIdentifier,
        bool isEnabled,
        string? nonSecretConfigJson,
        string secretReference,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ProvisioningDomainException("Provider profile display name is required.");
        }

        if (string.IsNullOrWhiteSpace(secretReference))
        {
            throw new ProvisioningDomainException("Provider profile secret reference is required.");
        }

        DisplayName = displayName.Trim();
        AccountIdentifier = string.IsNullOrWhiteSpace(accountIdentifier) ? null : accountIdentifier.Trim();
        IsEnabled = isEnabled;
        NonSecretConfigJson = string.IsNullOrWhiteSpace(nonSecretConfigJson) ? "{}" : nonSecretConfigJson.Trim();
        SecretReference = secretReference.Trim();
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Sets whether this profile is the default for its provider.
    /// </summary>
    public void SetDefault(bool isDefault, DateTimeOffset utcNow)
    {
        IsDefault = isDefault;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>
    /// Records the latest usage timestamp when bound to a provisioning operation.
    /// </summary>
    public void MarkUsed(DateTimeOffset utcNow)
    {
        LastUsedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }
}
