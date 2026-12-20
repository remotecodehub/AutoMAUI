namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret validation result for a secret reference (<c>secret:...</c> or legacy <c>env:...</c>).
/// </summary>
/// <param name="Reference">The evaluated secret reference.</param>
/// <param name="SourceKind">Resolution source (<c>SecretStore</c>, <c>Environment</c>, or <c>Invalid</c>).</param>
/// <param name="IsValid">True when the reference syntax is valid and resolves to a non-empty secret value.</param>
/// <param name="DiagnosticMessage">Safe non-secret diagnostic message.</param>
/// <param name="ValidatedAtUtc">UTC timestamp of validation.</param>
public sealed record SecretReferenceValidationResult(
    string Reference,
    string SourceKind,
    bool IsValid,
    string DiagnosticMessage,
    DateTimeOffset ValidatedAtUtc);
