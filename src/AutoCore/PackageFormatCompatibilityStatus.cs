namespace AutoCore;

/// <summary>
/// Status classification resulting from evaluating an automation package format version against consumer capabilities.
/// </summary>
public enum PackageFormatCompatibilityStatus
{
    /// <summary>
    /// Format version is explicitly recognized and supported by the consumer/runtime.
    /// </summary>
    Supported,

    /// <summary>
    /// Format version is structurally valid and precedes supported versions, but lacks direct runtime support or an applicable migration.
    /// </summary>
    UnsupportedOlder,

    /// <summary>
    /// Format version is structurally valid and exceeds consumer capabilities (future version).
    /// </summary>
    UnsupportedFuture,

    /// <summary>
    /// Format version is structurally valid and situated numerically between supported versions, but is not in the recognized set.
    /// </summary>
    UnsupportedIntermediate,

    /// <summary>
    /// Format version is missing, malformed, or cannot be safely classified.
    /// </summary>
    InvalidOrUnknown,

    /// <summary>
    /// Manifest document is structurally invalid (e.g. missing file, invalid JSON, or non-object root) before version evaluation.
    /// </summary>
    InvalidDocument,

    /// <summary>
    /// Consumer supported versions configuration is invalid (e.g. empty or containing malformed version entries).
    /// </summary>
    InvalidConfiguration
}

