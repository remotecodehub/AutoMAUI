namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity for centrally stored secrets encrypted at rest with authenticated AES-256-GCM.
/// Plaintext secret values are never stored in this table.
/// </summary>
internal sealed class EncryptedSecretEntity
{
    /// <summary>
    /// Gets or sets the unique primary key.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the normalized stable secret reference (for example, <c>secret:colab.personal</c>).
    /// </summary>
    public string Reference { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional compute provider enum integer value.
    /// </summary>
    public int? Provider { get; set; }

    /// <summary>
    /// Gets or sets the logical secret category (for example, <c>ProviderCredential</c>).
    /// </summary>
    public string Category { get; set; } = "ProviderCredential";

    /// <summary>
    /// Gets or sets an optional non-secret description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the versioned, Base64-encoded AES-256-GCM ciphertext envelope (<c>v1:&lt;nonce&gt;:&lt;tag&gt;:&lt;ciphertext&gt;</c>).
    /// </summary>
    public string EncryptedValue { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the monotonically increasing rotation version number.
    /// </summary>
    public int KeyVersion { get; set; } = 1;

    /// <summary>
    /// Gets or sets the actor user ID who created the secret.
    /// </summary>
    public string CreatedByUserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the actor user ID who last updated or rotated the secret.
    /// </summary>
    public string UpdatedByUserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last update timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC timestamp of the most recent rotation.
    /// </summary>
    public DateTimeOffset? LastRotatedAtUtc { get; set; }
}
