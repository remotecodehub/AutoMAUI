using System.Text.Json.Serialization;

namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Granular credential validation state returned by provider profile validation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CredentialValidationStatus
{
    /// <summary>Credentials are present, structurally valid, and (when requested) verified with the provider.</summary>
    Valid = 0,

    /// <summary>The profile is disabled.</summary>
    Disabled = 1,

    /// <summary>No secret reference is configured or the referenced secret does not exist.</summary>
    Missing = 2,

    /// <summary>The stored secret payload is malformed or missing required fields.</summary>
    Malformed = 3,

    /// <summary>The credential has expired and requires renewal.</summary>
    Expired = 4,

    /// <summary>The credential was revoked by the provider.</summary>
    Revoked = 5,

    /// <summary>OAuth token refresh failed.</summary>
    RefreshFailed = 6,

    /// <summary>The provider rejected authorization for this credential.</summary>
    Unauthorized = 7,

    /// <summary>The provider endpoint could not be reached for live verification.</summary>
    ProviderUnavailable = 8
}

/// <summary>Explicit administrative reset scopes executable only by Root administrators.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AdminResetScope
{
    /// <summary>Removes configured multi-account provider profiles.</summary>
    ProviderProfiles = 0,

    /// <summary>Removes encrypted provider secrets while preserving the encryption key ring.</summary>
    ProviderSecrets = 1,

    /// <summary>Rotates user security stamps to invalidate active login sessions.</summary>
    AuthSessions = 2,

    /// <summary>Revokes all active scoped API keys.</summary>
    ApiKeys = 3,

    /// <summary>Archives local provisioned GPU instance records.</summary>
    ProvisionedInstances = 4,

    /// <summary>Clears persisted allowlisted runtime configuration overrides.</summary>
    RuntimeConfiguration = 5,

    /// <summary>Clears workflow definitions, revisions, and execution history.</summary>
    WorkflowState = 6,

    /// <summary>Executes all non-destructive operational reset scopes while preserving Root, SQLite, models, and encryption keys.</summary>
    CompleteReset = 7
}

/// <summary>Request payload for previewing or executing a Root-only administrative reset.</summary>
public sealed record AdminResetRequest(
    IReadOnlyList<AdminResetScope> Scopes,
    bool DryRun = true,
    bool ConfirmDestructive = false,
    string? ConfirmationPhrase = null);

/// <summary>Per-scope impact summary returned by <c>POST /api/v1/admin/reset</c>.</summary>
public sealed record AdminResetScopeReport(
    AdminResetScope Scope,
    int AffectedCount,
    string EffectDescription,
    bool Executed);

/// <summary>Structured report returned by <c>POST /api/v1/admin/reset</c>.</summary>
public sealed record AdminResetReport(
    bool DryRun,
    bool EncryptionKeysPreserved,
    bool DatabaseFilePreserved,
    int TotalAffectedCount,
    IReadOnlyList<AdminResetScopeReport> ScopeReports,
    DateTimeOffset EvaluatedAtUtc,
    string SummaryMessage);

/// <summary>Allowlisted runtime configuration descriptor (secrets are always masked).</summary>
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

/// <summary>Single proposed update to an allowlisted runtime configuration key.</summary>
public sealed record RuntimeConfigUpdateItem(string Key, string? Value);

/// <summary>Request payload for <c>POST /api/v1/admin/config/preview</c>.</summary>
public sealed record PreviewRuntimeConfigRequest(IReadOnlyList<RuntimeConfigUpdateItem> Updates);

/// <summary>Secret-safe preview of a single allowlisted configuration change.</summary>
public sealed record RuntimeConfigChangePreview(
    string Key,
    string Category,
    bool IsSecret,
    bool RequiresRestart,
    string PreviousDisplayValue,
    string ProposedDisplayValue);

/// <summary>Validation and restart-impact preview returned by <c>POST /api/v1/admin/config/preview</c>.</summary>
public sealed record RuntimeConfigPreviewResult(
    bool IsValid,
    bool RequiresRestart,
    IReadOnlyList<string> ValidationErrors,
    IReadOnlyList<RuntimeConfigChangePreview> Changes);

/// <summary>Request payload for <c>PUT /api/v1/admin/config</c>.</summary>
public sealed record ApplyRuntimeConfigRequest(
    IReadOnlyList<RuntimeConfigUpdateItem> Updates,
    bool ConfirmApply = false);

/// <summary>Result returned by <c>PUT /api/v1/admin/config</c>.</summary>
public sealed record RuntimeConfigApplyResult(
    int AppliedCount,
    bool RequiresRestart,
    IReadOnlyList<string> UpdatedKeys,
    DateTimeOffset AppliedAtUtc,
    string SummaryMessage);

/// <summary>Status of the restricted host-side restart supervisor integration.</summary>
public sealed record ServerRestartStatus(
    bool SupervisorConfigured,
    bool RestartInProgress,
    DateTimeOffset? LastRestartRequestedAtUtc,
    string? LastRestartOutcome,
    string DiagnosticMessage);

/// <summary>Request payload for <c>POST /api/v1/admin/restart</c>.</summary>
public sealed record SafeRestartRequest(
    bool ConfirmRestart = false,
    string? Reason = null);

/// <summary>Result returned by <c>POST /api/v1/admin/restart</c>.</summary>
public sealed record ServerRestartResult(
    bool Accepted,
    string Status,
    string CorrelationId,
    bool HealthVerified,
    DateTimeOffset RequestedAtUtc,
    string DiagnosticMessage);

/// <summary>Secret-free security and administrative audit entry.</summary>
public sealed record SecurityAuditEntryResponse(
    Guid Id,
    string EventType,
    string? ActorUserId,
    string? TargetId,
    bool Succeeded,
    string Details,
    string? IpAddress,
    DateTimeOffset OccurredAtUtc);

/// <summary>Authoritative list of selectable API key permission scopes returned by <c>GET /api/v1/api-keys/permissions</c>.</summary>
public sealed record SelectablePermissionsResponse(
    IReadOnlyList<string> Items,
    int Count);

/// <summary>Outcome of archiving/removing a local historical instance record.</summary>
public sealed record ArchiveInstanceResult(
    Guid InstanceId,
    bool Archived,
    bool RemoteCleanupVerified,
    string DiagnosticMessage,
    DateTimeOffset ArchivedAtUtc);

/// <summary>Summary returned by <c>POST /api/v1/provision/reconcile</c>.</summary>
public sealed record ReconcileInstancesReport(
    int InspectedCount,
    int UpdatedCount,
    int MarkedStaleOrFailedCount,
    int DisconnectedCount,
    DateTimeOffset EvaluatedAtUtc,
    string SummaryMessage);
