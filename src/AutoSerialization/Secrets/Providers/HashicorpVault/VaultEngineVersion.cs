namespace AutoSerialization.Secrets.Providers.HashicorpVault;

/// <summary>
/// Supported HashiCorp Vault Key-Value (KV) engine versions.
/// </summary>
public enum VaultEngineVersion
{
    /// <summary>
    /// KV Secret Engine Version 2 (default, versioned, endpoints at /v1/{mount}/data/{path}).
    /// </summary>
    V2,

    /// <summary>
    /// KV Secret Engine Version 1 (unversioned, endpoints at /v1/{mount}/{path}).
    /// </summary>
    V1
}
