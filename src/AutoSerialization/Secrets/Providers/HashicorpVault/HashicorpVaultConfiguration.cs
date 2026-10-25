using AutoSerialization;

namespace AutoSerialization.Secrets.Providers.HashicorpVault;

/// <summary>
/// Configuration for the HashiCorp Vault secret provider (Issue #5).
/// Holds connection endpoint, authentication credentials, and engine settings.
/// Never printed with raw credentials in logs or string representations.
/// </summary>
public sealed record HashicorpVaultConfiguration
{
    /// <summary>
    /// Default address for local or containerized Vault.
    /// </summary>
    public static readonly Uri DefaultServerUrl = new("http://127.0.0.1:8200");

    /// <summary>
    /// Base address of the Vault server (e.g. "http://127.0.0.1:8200" or "https://vault.corp.net:8200").
    /// </summary>
    public Uri ServerUrl { get; init; } = DefaultServerUrl;

    /// <summary>
    /// Runtime authentication token used with the X-Vault-Token HTTP header.
    /// Injected from environment or runtime host; never persisted in manifests or repository files.
    /// </summary>
    public string? Token { get; init; }

    /// <summary>
    /// Mount path of the KV secret engine in Vault (default: "secret").
    /// </summary>
    public string MountPath { get; init; } = "secret";

    /// <summary>
    /// Optional Vault Enterprise namespace (X-Vault-Namespace header).
    /// </summary>
    public string? Namespace { get; init; }

    /// <summary>
    /// KV secret engine version (default: V2).
    /// </summary>
    public VaultEngineVersion EngineVersion { get; init; } = VaultEngineVersion.V2;

    /// <summary>
    /// HTTP request timeout for communicating with Vault (default: 30 seconds).
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether to skip TLS certificate verification (useful in local dev/testing with self-signed certs).
    /// </summary>
    public bool SkipTlsVerification { get; init; } = false;

    /// <summary>
    /// Constructs a <see cref="HashicorpVaultConfiguration"/> by reading standard Vault environment variables.
    /// Reads VAULT_ADDR, VAULT_TOKEN, VAULT_MOUNT, VAULT_NAMESPACE, and VAULT_SKIP_VERIFY.
    /// </summary>
    public static HashicorpVaultConfiguration FromEnvironment(IEnvironmentVariableProvider? env = null)
    {
        env ??= SystemEnvironmentVariableProvider.Instance;

        string? addrStr = env.TryGetEnvironmentVariable("VAULT_ADDR", out var av) ? av : null;
        Uri serverUrl = DefaultServerUrl;
        if (!string.IsNullOrWhiteSpace(addrStr) && Uri.TryCreate(addrStr.Trim(), UriKind.Absolute, out var parsedUri))
        {
            serverUrl = parsedUri;
        }

        string? token = env.TryGetEnvironmentVariable("VAULT_TOKEN", out var tv) ? tv : null;
        string? mount = env.TryGetEnvironmentVariable("VAULT_MOUNT", out var mv) ? mv : null;
        string? ns = env.TryGetEnvironmentVariable("VAULT_NAMESPACE", out var nv) ? nv : null;
        string? skipVerifyStr = env.TryGetEnvironmentVariable("VAULT_SKIP_VERIFY", out var sv) ? sv : null;
        bool skipVerify = string.Equals(skipVerifyStr, "1", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(skipVerifyStr, "true", StringComparison.OrdinalIgnoreCase);

        string? engineStr = env.TryGetEnvironmentVariable("VAULT_ENGINE_VERSION", out var ev) ? ev : null;
        var engineVersion = string.Equals(engineStr, "v1", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(engineStr, "1", StringComparison.OrdinalIgnoreCase)
            ? VaultEngineVersion.V1
            : VaultEngineVersion.V2;

        return new HashicorpVaultConfiguration
        {
            ServerUrl = serverUrl,
            Token = string.IsNullOrWhiteSpace(token) ? null : token.Trim(),
            MountPath = string.IsNullOrWhiteSpace(mount) ? "secret" : mount.Trim().Trim('/'),
            Namespace = string.IsNullOrWhiteSpace(ns) ? null : ns.Trim(),
            SkipTlsVerification = skipVerify,
            EngineVersion = engineVersion
        };
    }

    /// <summary>
    /// Returns the server address suitable for diagnostics, logs, and string representations:
    /// scheme, host, port, and path only. Embedded user information, query strings, and fragments
    /// (which may carry credentials) are always removed.
    /// </summary>
    public string GetRedactedServerUrl()
    {
        if (!ServerUrl.IsAbsoluteUri)
        {
            return "[RELATIVE-URI]";
        }

        return ServerUrl.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
    }

    /// <summary>
    /// Returns a safe string representation with credentials masked.
    /// </summary>
    public override string ToString()
    {
        string tokenDisplay = string.IsNullOrEmpty(Token) ? "[NOT SET]" : "[REDACTED]";
        return $"HashicorpVaultConfiguration {{ ServerUrl = {GetRedactedServerUrl()}, MountPath = '{MountPath}', Token = {tokenDisplay}, EngineVersion = {EngineVersion}, Timeout = {Timeout.TotalSeconds}s }}";
    }
}
