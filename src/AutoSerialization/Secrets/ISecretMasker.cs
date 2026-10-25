namespace AutoSerialization.Secrets;

/// <summary>
/// Service for masking sensitive secret values from logs, diagnostics, exception messages,
/// reports, and test output.
/// </summary>
public interface ISecretMasker
{
    /// <summary>
    /// Registers a secret value to be masked.
    /// </summary>
    /// <param name="secretValue">The secret value to redact.</param>
    void RegisterSecret(string? secretValue);

    /// <summary>
    /// Masks all known registered secret values in the input text with '***'.
    /// </summary>
    /// <param name="text">Input text to mask.</param>
    /// <returns>Redacted text with all secret values masked.</returns>
    string Mask(string? text);

    /// <summary>
    /// Checks whether the specified text contains any known registered secret value.
    /// </summary>
    /// <param name="text">Text to check.</param>
    /// <returns>True if any registered secret is found in the text; otherwise false.</returns>
    bool ContainsSecret(string? text);
}
