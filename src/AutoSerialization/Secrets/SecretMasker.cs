namespace AutoSerialization.Secrets;

/// <summary>
/// Thread-safe implementation of <see cref="ISecretMasker"/>.
/// Redacts registered secret values, ensuring longer secret values are substituted before shorter ones.
/// </summary>
public sealed class SecretMasker : ISecretMasker
{
    private const string MaskReplacement = "***";
    private const int MinSecretLengthToMask = 3;

    private readonly object _syncRoot = new();
    private readonly HashSet<string> _secrets = new(StringComparer.Ordinal);
    private string[] _orderedSecrets = [];

    public void RegisterSecret(string? secretValue)
    {
        if (string.IsNullOrWhiteSpace(secretValue) || secretValue.Length < MinSecretLengthToMask)
        {
            return;
        }

        lock (_syncRoot)
        {
            if (_secrets.Add(secretValue))
            {
                // Order descending by length so longer patterns are replaced first
                _orderedSecrets = _secrets
                    .OrderByDescending(s => s.Length)
                    .ToArray();
            }
        }
    }

    public string Mask(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        string[] secrets;
        lock (_syncRoot)
        {
            secrets = _orderedSecrets;
        }

        if (secrets.Length == 0)
        {
            return text;
        }

        string result = text;
        foreach (var secret in secrets)
        {
            if (result.Contains(secret, StringComparison.Ordinal))
            {
                result = result.Replace(secret, MaskReplacement, StringComparison.Ordinal);
            }
        }

        return result;
    }

    public bool ContainsSecret(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        string[] secrets;
        lock (_syncRoot)
        {
            secrets = _orderedSecrets;
        }

        foreach (var secret in secrets)
        {
            if (text.Contains(secret, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
