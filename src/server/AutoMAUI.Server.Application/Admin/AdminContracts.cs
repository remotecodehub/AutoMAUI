namespace AutoMAUI.Server.Application.Admin;

/// <summary>
/// Request payload for previewing or executing a Root-only administrative reset.
/// </summary>
public sealed record AdminResetRequest(
    IReadOnlyList<AdminResetScope> Scopes,
    bool DryRun = true,
    bool ConfirmDestructive = false,
    string? ConfirmationPhrase = null);

/// <summary>
/// Per-scope impact summary produced by dry-run preview or execution.
/// </summary>
public sealed record AdminResetScopeReport(
    AdminResetScope Scope,
    int AffectedCount,
    string EffectDescription,
    bool Executed);

/// <summary>
/// Structured report returned by <c>POST /api/v1/admin/reset</c>.
/// </summary>
public sealed record AdminResetReport(
    bool DryRun,
    bool EncryptionKeysPreserved,
    bool DatabaseFilePreserved,
    int TotalAffectedCount,
    IReadOnlyList<AdminResetScopeReport> ScopeReports,
    DateTimeOffset EvaluatedAtUtc,
    string SummaryMessage);

/// <summary>
/// Allowlisted runtime configuration descriptor returned to Root administrators (secret values are always masked).
/// </summary>
public sealed record RuntimeConfigEntryDescriptor(
    string Key,
    string Category,
    string ValueType,
    bool IsSecret,
    bool RequiresRestart,
    bool IsConfigured,
    string? CurrentValue,
    string DefaultValue,
    IReadOnlyList<string>? AllowedValues,
    string Description);

/// <summary>
/// Single proposed update to an allowlisted runtime configuration key.
/// </summary>
public sealed record RuntimeConfigUpdateItem(string Key, string? Value);

/// <summary>
/// Preview result validating proposed configuration changes and classifying restart requirements.
/// </summary>
public sealed record RuntimeConfigPreviewResult(
    bool IsValid,
    bool RequiresRestart,
    IReadOnlyList<string> ValidationErrors,
    IReadOnlyList<RuntimeConfigChangePreview> Changes);

/// <summary>
/// Secret-safe preview of a single allowlisted configuration change.
/// </summary>
public sealed record RuntimeConfigChangePreview(
    string Key,
    string Category,
    bool IsSecret,
    bool RequiresRestart,
    string PreviousDisplayValue,
    string ProposedDisplayValue);

/// <summary>
/// Result of applying validated runtime configuration updates.
/// </summary>
public sealed record RuntimeConfigApplyResult(
    int AppliedCount,
    bool RequiresRestart,
    IReadOnlyList<string> UpdatedKeys,
    DateTimeOffset AppliedAtUtc,
    string SummaryMessage);

/// <summary>
/// Status of the safe host-side restart supervisor integration.
/// </summary>
public sealed record ServerRestartStatus(
    bool SupervisorConfigured,
    bool RestartInProgress,
    DateTimeOffset? LastRestartRequestedAtUtc,
    string? LastRestartOutcome,
    string DiagnosticMessage);

/// <summary>
/// Result of requesting an authenticated server container restart through the host-side supervisor.
/// </summary>
public sealed record ServerRestartResult(
    bool Accepted,
    string Status,
    string CorrelationId,
    bool HealthVerified,
    DateTimeOffset RequestedAtUtc,
    string DiagnosticMessage);
