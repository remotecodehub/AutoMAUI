using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Cli.Services;

/// <summary>
/// OS-protected <see cref="ISecretStore"/> for the AutoMAUI Console CLI.
/// Uses Windows DPAPI (<c>CryptProtectData</c> / <c>CryptUnprotectData</c>, current-user scope) on Windows
/// and user-restricted (<c>0600</c>) AES-256-GCM encrypted storage on Linux/macOS. Never writes plaintext credential files.
/// </summary>
public sealed class ConsoleOsSecretStore : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AutoMAUI.Client.Cli.OsSecretStore.v1");
    private readonly string _storagePath;
    private readonly Lock _fileLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleOsSecretStore"/> class.
    /// </summary>
    /// <param name="storagePath">Optional explicit encrypted storage path (defaults to per-user local app data).</param>
    public ConsoleOsSecretStore(string? storagePath = null)
    {
        if (!string.IsNullOrWhiteSpace(storagePath))
        {
            _storagePath = storagePath;
        }
        else
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            }

            _storagePath = Path.Combine(baseDir, "AutoMAUI", "cli-secrets.enc");
        }
    }

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_fileLock)
        {
            var dict = LoadDictionary();
            return Task.FromResult(dict.TryGetValue(key, out var value) ? value : null);
        }
    }

    /// <inheritdoc />
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_fileLock)
        {
            var dict = LoadDictionary();
            dict[key] = value;
            SaveDictionary(dict);
            return Task.CompletedTask;
        }
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_fileLock)
        {
            var dict = LoadDictionary();
            if (dict.Remove(key))
            {
                SaveDictionary(dict);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Loads and decrypts the OS-protected secret dictionary from disk.
    /// </summary>
    private Dictionary<string, string> LoadDictionary()
    {
        if (!File.Exists(_storagePath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var encryptedBytes = File.ReadAllBytes(_storagePath);
        if (encryptedBytes.Length == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var plainBytes = UnprotectBytes(encryptedBytes);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(plainBytes)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    /// <summary>
    /// Encrypts and atomically persists the secret dictionary with user-only permissions.
    /// </summary>
    private void SaveDictionary(Dictionary<string, string> dict)
    {
        var dir = Path.GetDirectoryName(_storagePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var plainBytes = JsonSerializer.SerializeToUtf8Bytes(dict);
        try
        {
            var encrypted = ProtectBytes(plainBytes);
            var tempFile = $"{_storagePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(tempFile, encrypted);

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(tempFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.Move(tempFile, _storagePath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    /// <summary>
    /// Protects bytes using Windows DPAPI (CurrentUser) on Windows or user/machine-scoped AES-256-GCM on Unix.
    /// </summary>
    private static byte[] ProtectBytes(byte[] plaintext)
    {
        if (OperatingSystem.IsWindows())
        {
            return ProtectWindowsDpapi(plaintext);
        }

        var key = DeriveUnixUserKey();
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var ciphertext = new byte[plaintext.Length];
        try
        {
            using var aes = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Entropy);

            var output = new byte[nonce.Length + tag.Length + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, output, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, output, nonce.Length, tag.Length);
            Buffer.BlockCopy(ciphertext, 0, output, nonce.Length + tag.Length, ciphertext.Length);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Unprotects bytes using Windows DPAPI on Windows or user/machine-scoped AES-256-GCM on Unix.
    /// </summary>
    private static byte[] UnprotectBytes(byte[] protectedBytes)
    {
        if (OperatingSystem.IsWindows())
        {
            return UnprotectWindowsDpapi(protectedBytes);
        }

        var nonceLen = AesGcm.NonceByteSizes.MaxSize;
        var tagLen = AesGcm.TagByteSizes.MaxSize;
        if (protectedBytes.Length < nonceLen + tagLen)
        {
            throw new CryptographicException("Protected secret store file is truncated.");
        }

        var key = DeriveUnixUserKey();
        var nonce = protectedBytes.AsSpan(0, nonceLen);
        var tag = protectedBytes.AsSpan(nonceLen, tagLen);
        var ciphertext = protectedBytes.AsSpan(nonceLen + tagLen);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, tagLen);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, Entropy);
            return plaintext;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Derives a user- and host-scoped 256-bit key for non-Windows CLI hosts.
    /// </summary>
    private static byte[] DeriveUnixUserKey()
    {
        var material = Encoding.UTF8.GetBytes($"{Environment.UserName}|{Environment.MachineName}|{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}");
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, material, 32, Entropy, Encoding.UTF8.GetBytes("UnixCliSecretKey.v1"));
    }

    /// <summary>
    /// Encrypts bytes via Windows DPAPI <c>CryptProtectData</c> (current user scope, UI forbidden).
    /// </summary>
    private static byte[] ProtectWindowsDpapi(byte[] plaintext)
    {
        var inHandle = GCHandle.Alloc(plaintext, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        var outBlob = default(DataBlob);
        try
        {
            var inBlob = new DataBlob { Size = plaintext.Length, Data = inHandle.AddrOfPinnedObject() };
            var entropyBlob = new DataBlob { Size = Entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };

            if (!CryptProtectData(ref inBlob, null, ref entropyBlob, nint.Zero, nint.Zero, CryptProtectUiForbidden, out outBlob))
            {
                throw new CryptographicException($"Windows DPAPI CryptProtectData failed (Win32 error {Marshal.GetLastWin32Error()}).");
            }

            var result = new byte[outBlob.Size];
            Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
            return result;
        }
        finally
        {
            if (outBlob.Data != nint.Zero) LocalFree(outBlob.Data);
            entropyHandle.Free();
            inHandle.Free();
        }
    }

    /// <summary>
    /// Decrypts bytes via Windows DPAPI <c>CryptUnprotectData</c> (current user scope, UI forbidden).
    /// </summary>
    private static byte[] UnprotectWindowsDpapi(byte[] ciphertext)
    {
        var inHandle = GCHandle.Alloc(ciphertext, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        var outBlob = default(DataBlob);
        try
        {
            var inBlob = new DataBlob { Size = ciphertext.Length, Data = inHandle.AddrOfPinnedObject() };
            var entropyBlob = new DataBlob { Size = Entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };

            if (!CryptUnprotectData(ref inBlob, nint.Zero, ref entropyBlob, nint.Zero, nint.Zero, CryptProtectUiForbidden, out outBlob))
            {
                throw new CryptographicException($"Windows DPAPI CryptUnprotectData failed (Win32 error {Marshal.GetLastWin32Error()}).");
            }

            var result = new byte[outBlob.Size];
            Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
            return result;
        }
        finally
        {
            if (outBlob.Data != nint.Zero) LocalFree(outBlob.Data);
            entropyHandle.Free();
            inHandle.Free();
        }
    }

    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public nint Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? dataDescr,
        ref DataBlob optionalEntropy,
        nint reserved,
        nint promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        nint dataDescr,
        ref DataBlob optionalEntropy,
        nint reserved,
        nint promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint LocalFree(nint hMem);
}
