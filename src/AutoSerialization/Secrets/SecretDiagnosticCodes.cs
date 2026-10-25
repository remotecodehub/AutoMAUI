using AutoCore;

namespace AutoSerialization.Secrets;

/// <summary>
/// Stable diagnostic error and warning codes for secret declarations, provider resolution,
/// masking, and configuration (Issue #5).
/// </summary>
public static class SecretDiagnosticCodes
{
    /// <summary>
    /// Secret reference could not be found or resolved in the configured provider.
    /// </summary>
    public const string SecretNotFound = DiagnosticCodes.SecretNotFound; // SEC001

    /// <summary>
    /// The secret provider endpoint is unreachable or timed out.
    /// </summary>
    public const string SecretProviderUnavailable = DiagnosticCodes.SecretProviderUnavailable; // SEC002

    /// <summary>
    /// Authentication with the secret provider failed (e.g. invalid or expired token).
    /// </summary>
    public const string SecretAuthenticationFailed = DiagnosticCodes.SecretAuthenticationFailed; // SEC003

    /// <summary>
    /// The declared secret reference format is invalid or cannot be parsed.
    /// </summary>
    public const string InvalidSecretReference = DiagnosticCodes.InvalidSecretReference; // SEC004

    /// <summary>
    /// The secret provider configuration is invalid or missing required runtime settings.
    /// </summary>
    public const string SecretProviderConfigurationInvalid = DiagnosticCodes.SecretProviderConfigurationInvalid; // SEC005

    /// <summary>
    /// General failure while resolving a secret from the provider.
    /// </summary>
    public const string SecretResolutionFailed = DiagnosticCodes.SecretResolutionFailed; // SEC006

    /// <summary>
    /// No matching secret provider is registered for the specified provider name or scheme.
    /// </summary>
    public const string SecretProviderNotFound = DiagnosticCodes.SecretProviderNotFound; // SEC007

    /// <summary>
    /// A required secret declaration could not be resolved at runtime.
    /// </summary>
    public const string RequiredSecretMissing = DiagnosticCodes.RequiredSecretMissing; // SEC008

    /// <summary>
    /// Manifest declaration syntax is invalid.
    /// </summary>
    public const string InvalidSecretDeclaration = DiagnosticCodes.InvalidSecretDeclaration; // PKG080

    /// <summary>
    /// Duplicate secret declaration in manifest.
    /// </summary>
    public const string DuplicateSecretDeclaration = DiagnosticCodes.DuplicateSecretDeclaration; // PKG081

    /// <summary>
    /// Secret values are forbidden in serialized packages or manifests.
    /// </summary>
    public const string SecretValueNotAllowed = DiagnosticCodes.SecretValueNotAllowed; // PKG082
}
