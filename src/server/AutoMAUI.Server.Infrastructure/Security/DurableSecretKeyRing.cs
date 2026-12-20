using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Manages durable, master-key-protected AES-256-GCM encryption key material persisted across container restarts.
/// Never generates ephemeral in-memory keys and never overwrites an existing key ring file on master-key mismatch.
/// </summary>
internal sealed class DurableSecretKeyRing
{
    /// <summary>Key ring filename stored inside <see cref="SecretProtectionOptions.KeyDirectory"/>.</summary>
    private const string KeyRingFileName = "automaui-secret-keyring.json";

    /// <summary>Envelope format version prefix for encrypted secrets.</summary>
    private const string EnvelopeVersion = "v1";

    /// <summary>HKDF info string for deriving the key-wrapping KEK from the configured master key.</summary>
    private static readonly byte[] KekInfo = Encoding.UTF8.GetBytes("AutoMAUI.SecretStore.KEK.v1");

    /// <summary>HKDF salt string for KEK derivation.</summary>
    private static readonly byte[] KekSalt = Encoding.UTF8.GetBytes("AutoMAUI.SecretStore.Salt.v1");

    /// <summary>AAD binding for wrapped DEK storage.</summary>
    private static readonly byte[] DekWrapAad = Encoding.UTF8.GetBytes("AutoMAUI.SecretStore.DEK.v1");

    private readonly IOptions<SecretProtectionOptions> _secretOptions;
    private readonly IOptions<JwtOptions> _jwtOptions;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _keyLock = new();
    private byte[]? _cachedDek;

    /// <summary>
    /// Initializes a new instance of the <see cref="DurableSecretKeyRing"/> class.
    /// </summary>
    public DurableSecretKeyRing(
        IOptions<SecretProtectionOptions> secretOptions,
        IOptions<JwtOptions> jwtOptions,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(secretOptions);
        ArgumentNullException.ThrowIfNull(jwtOptions);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _secretOptions = secretOptions;
        _jwtOptions = jwtOptions;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Gets a value indicating whether a stable master key (at least 256 bits) is configured.
    /// </summary>
    public bool IsMasterKeyConfigured
    {
        get
        {
            var rawMaster = !string.IsNullOrWhiteSpace(_secretOptions.Value.MasterKey)
                ? _secretOptions.Value.MasterKey
                : _jwtOptions.Value.SigningKey;
            return JwtTokenGenerator.ResolveSigningKeyBytes(rawMaster).Length >= 32;
        }
    }

    /// <summary>
    /// Encrypts a plaintext secret value using authenticated AES-256-GCM bound to <paramref name="normalizedReference"/>.
    /// </summary>
    public string Encrypt(string normalizedReference, string plaintextValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedReference);
        ArgumentNullException.ThrowIfNull(plaintextValue);

        var dek = GetOrLoadDataEncryptionKey();
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintextValue);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var aad = BuildSecretAad(normalizedReference);

        try
        {
            using var aes = new AesGcm(dek, AesGcm.TagByteSizes.MaxSize);
            aes.Encrypt(nonce, plaintextBytes, ciphertext, tag, aad);

            return $"{EnvelopeVersion}:{Convert.ToBase64String(nonce)}:{Convert.ToBase64String(tag)}:{Convert.ToBase64String(ciphertext)}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    /// <summary>
    /// Decrypts and authenticates a stored secret envelope bound to <paramref name="normalizedReference"/>.
    /// </summary>
    public string Decrypt(string normalizedReference, string envelope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope);

        var parts = envelope.Split(':', 4);
        if (parts.Length != 4 || !string.Equals(parts[0], EnvelopeVersion, StringComparison.Ordinal))
        {
            throw new CryptographicException("Stored secret envelope format is invalid or unsupported.");
        }

        var dek = GetOrLoadDataEncryptionKey();
        var nonce = Convert.FromBase64String(parts[1]);
        var tag = Convert.FromBase64String(parts[2]);
        var ciphertext = Convert.FromBase64String(parts[3]);
        var plaintextBytes = new byte[ciphertext.Length];
        var aad = BuildSecretAad(normalizedReference);

        try
        {
            using var aes = new AesGcm(dek, AesGcm.TagByteSizes.MaxSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintextBytes, aad);
            return Encoding.UTF8.GetString(plaintextBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    /// <summary>
    /// Loads the durable wrapped Data Encryption Key from disk, or creates and persists a new wrapped DEK on first run.
    /// </summary>
    private byte[] GetOrLoadDataEncryptionKey()
    {
        if (_cachedDek is not null)
        {
            return _cachedDek;
        }

        lock (_keyLock)
        {
            if (_cachedDek is not null)
            {
                return _cachedDek;
            }

            var kek = DeriveKeyEncryptionKey();
            var keyDir = ResolveKeyDirectory();
            Directory.CreateDirectory(keyDir);
            var keyFilePath = Path.Combine(keyDir, KeyRingFileName);

            try
            {
                if (File.Exists(keyFilePath))
                {
                    var json = File.ReadAllText(keyFilePath, Encoding.UTF8);
                    var doc = JsonSerializer.Deserialize<PersistedKeyRingDocument>(json)
                        ?? throw new CryptographicException("Persisted secret key ring file is corrupt.");

                    var nonce = Convert.FromBase64String(doc.NonceBase64);
                    var tag = Convert.FromBase64String(doc.TagBase64);
                    var wrappedDek = Convert.FromBase64String(doc.WrappedDekBase64);
                    var dek = new byte[wrappedDek.Length];

                    using var aes = new AesGcm(kek, AesGcm.TagByteSizes.MaxSize);
                    aes.Decrypt(nonce, wrappedDek, tag, dek, DekWrapAad);

                    if (dek.Length != 32)
                    {
                        CryptographicOperations.ZeroMemory(dek);
                        throw new CryptographicException("Unwrapped secret Data Encryption Key has an invalid length.");
                    }

                    _cachedDek = dek;
                    return _cachedDek;
                }

                // First-time initialization: generate a 256-bit DEK and wrap it with the master KEK before persisting.
                var newDek = RandomNumberGenerator.GetBytes(32);
                var wrapNonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
                var wrapTag = new byte[AesGcm.TagByteSizes.MaxSize];
                var wrapped = new byte[newDek.Length];

                using (var aes = new AesGcm(kek, AesGcm.TagByteSizes.MaxSize))
                {
                    aes.Encrypt(wrapNonce, newDek, wrapped, wrapTag, DekWrapAad);
                }

                var persisted = new PersistedKeyRingDocument(
                    Version: EnvelopeVersion,
                    CreatedAtUtc: _timeProvider.GetUtcNow(),
                    NonceBase64: Convert.ToBase64String(wrapNonce),
                    TagBase64: Convert.ToBase64String(wrapTag),
                    WrappedDekBase64: Convert.ToBase64String(wrapped));

                var serialized = JsonSerializer.Serialize(persisted, new JsonSerializerOptions { WriteIndented = true });
                var tempPath = $"{keyFilePath}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tempPath, serialized, Encoding.UTF8);
                File.Move(tempPath, keyFilePath, overwrite: false);

                _cachedDek = newDek;
                return _cachedDek;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kek);
            }
        }
    }

    /// <summary>
    /// Derives a 256-bit Key Encryption Key (KEK) from <c>SecretProtection:MasterKey</c> (or <c>Jwt:SigningKey</c> fallback).
    /// </summary>
    private byte[] DeriveKeyEncryptionKey()
    {
        var rawMaster = !string.IsNullOrWhiteSpace(_secretOptions.Value.MasterKey)
            ? _secretOptions.Value.MasterKey
            : _jwtOptions.Value.SigningKey;

        var ikm = JwtTokenGenerator.ResolveSigningKeyBytes(rawMaster);
        if (ikm.Length < 32)
        {
            throw new InvalidOperationException(
                "A stable master key (AUTOMAI_SECRET_MASTER_KEY / SecretProtection:MasterKey, or JWT_KEY) of at least 256 bits is required to protect encrypted secrets at rest.");
        }

        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, outputLength: 32, salt: KekSalt, info: KekInfo);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ikm);
        }
    }

    /// <summary>
    /// Resolves the absolute durable key directory path.
    /// </summary>
    internal string ResolveKeyDirectory()
    {
        var configured = _secretOptions.Value.KeyDirectory;
        return Path.IsPathRooted(configured)
            ? configured
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configured));
    }

    /// <summary>
    /// Builds Associated Authenticated Data binding ciphertext to a specific normalized secret reference.
    /// </summary>
    private static byte[] BuildSecretAad(string normalizedReference) =>
        Encoding.UTF8.GetBytes($"automaui-secret-v1:{normalizedReference}");

    /// <summary>
    /// Serializable representation of the master-key-wrapped DEK stored on the durable key volume.
    /// </summary>
    private sealed record PersistedKeyRingDocument(
        string Version,
        DateTimeOffset CreatedAtUtc,
        string NonceBase64,
        string TagBase64,
        string WrappedDekBase64);
}
