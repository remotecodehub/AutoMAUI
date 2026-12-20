using AutoMAUI.Server.Application.Common;

namespace AutoMAUI.Server.Application.Admin;

/// <summary>
/// Root-only administrative operations service for granular reset (with dry-run preview),
/// allowlisted runtime configuration management, and authenticated host-supervisor container restart.
/// </summary>
public interface IAdminOperationsService
{
    /// <summary>
    /// Previews (when <c>DryRun=true</c>) or executes selected administrative reset scopes with full audit logging.
    /// </summary>
    Task<ApplicationResult<AdminResetReport>> ExecuteResetAsync(
        string actorUserId,
        AdminResetRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all allowlisted runtime configuration entries with secrets strictly masked.
    /// </summary>
    Task<IReadOnlyList<RuntimeConfigEntryDescriptor>> GetRuntimeConfigurationAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and previews proposed changes to allowlisted runtime configuration keys.
    /// </summary>
    Task<RuntimeConfigPreviewResult> PreviewRuntimeConfigurationAsync(
        IReadOnlyList<RuntimeConfigUpdateItem> updates,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists validated runtime configuration overrides (non-secrets in SQLite, secrets in <see cref="Security.ISecretStore"/>)
    /// and records a secret-free audit entry.
    /// </summary>
    Task<ApplicationResult<RuntimeConfigApplyResult>> ApplyRuntimeConfigurationAsync(
        string actorUserId,
        IReadOnlyList<RuntimeConfigUpdateItem> updates,
        bool confirmApply,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the status of the restricted host-side restart supervisor integration.
    /// </summary>
    ServerRestartStatus GetRestartStatus();

    /// <summary>
    /// Requests an authenticated restart through the restricted host-side supervisor (never mounting docker.sock into the API container).
    /// </summary>
    Task<ApplicationResult<ServerRestartResult>> RequestSafeRestartAsync(
        string actorUserId,
        bool confirmRestart,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
