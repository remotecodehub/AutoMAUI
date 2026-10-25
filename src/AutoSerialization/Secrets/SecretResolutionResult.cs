using AutoCore;

namespace AutoSerialization.Secrets;

/// <summary>
/// Structured result of resolving a secret from a secret provider.
/// For security, <see cref="ToString"/> never reveals the secret value.
/// </summary>
public sealed class SecretResolutionResult
{
    /// <summary>
    /// Gets whether the secret was resolved successfully.
    /// </summary>
    public bool IsSuccess => Status == SecretResolutionStatus.Success;

    /// <summary>
    /// Gets the resolution status category.
    /// </summary>
    public SecretResolutionStatus Status { get; }

    /// <summary>
    /// Gets the resolved plaintext secret value, or null if resolution was unsuccessful.
    /// In-memory only; never written to logs, diagnostics, or serialized output.
    /// </summary>
    public string? Value { get; }

    /// <summary>
    /// Gets the reference that was evaluated.
    /// </summary>
    public SecretReference Reference { get; }

    /// <summary>
    /// Structured diagnostic describing any failure, or null on success.
    /// </summary>
    public PackageDiagnostic? Diagnostic { get; }

    private SecretResolutionResult(
        SecretResolutionStatus status,
        SecretReference reference,
        string? value,
        PackageDiagnostic? diagnostic)
    {
        Status = status;
        Reference = reference;
        Value = value;
        Diagnostic = diagnostic;
    }

    /// <summary>
    /// Creates a successful resolution result.
    /// </summary>
    public static SecretResolutionResult Success(SecretReference reference, string value)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(value);
        return new SecretResolutionResult(SecretResolutionStatus.Success, reference, value, null);
    }

    /// <summary>
    /// Creates a result indicating the secret was not found in the provider.
    /// </summary>
    public static SecretResolutionResult NotFound(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretNotFound,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.NotFound, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating authentication or authorization failure with the provider.
    /// </summary>
    public static SecretResolutionResult AuthenticationFailed(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretAuthenticationFailed,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.AuthenticationFailed, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating the provider was unreachable or timed out.
    /// </summary>
    public static SecretResolutionResult ProviderUnavailable(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretProviderUnavailable,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.ProviderUnavailable, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating an invalid or malformed secret reference.
    /// </summary>
    public static SecretResolutionResult InvalidReference(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.InvalidSecretReference,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.InvalidReference, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating provider configuration is missing or invalid.
    /// </summary>
    public static SecretResolutionResult ConfigurationInvalid(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretProviderConfigurationInvalid,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.ConfigurationInvalid, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating no provider is registered for the specified name or hint.
    /// </summary>
    public static SecretResolutionResult ProviderNotFound(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretProviderNotFound,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.ProviderNotFound, reference, null, diag);
    }

    /// <summary>
    /// Creates a result indicating a general failure while querying the provider.
    /// </summary>
    public static SecretResolutionResult ProviderError(SecretReference reference, string providerName, string message)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var diag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretResolutionFailed,
            message,
            DiagnosticSeverity.Error,
            reference.LogicalName);
        return new SecretResolutionResult(SecretResolutionStatus.ProviderError, reference, null, diag);
    }

    /// <summary>
    /// Redacts the secret value so it is never leaked via string conversion.
    /// </summary>
    public override string ToString()
    {
        return $"SecretResolutionResult {{ Status = {Status}, IsSuccess = {IsSuccess}, Target = '{Reference.LogicalName}', Value = [REDACTED] }}";
    }
}
