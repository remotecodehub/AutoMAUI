namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret status report for the idempotent first-run Identity and Root administrator bootstrap process.
/// </summary>
/// <param name="RolesSeeded">Whether all canonical RBAC roles and permission claims were ensured.</param>
/// <param name="RootUserExists">Whether a Root administrator account exists in Identity persistence.</param>
/// <param name="RootUserCreatedThisRun">Whether the Root user was created during the current server startup.</param>
/// <param name="BootstrapEmailDelivered">Whether the bootstrap temporary password email was successfully delivered (when created).</param>
/// <param name="SeedEmailConfigured">Whether <c>SEED_USER_EMAIL</c> was configured.</param>
/// <param name="RootMustChangePassword">Whether the existing Root user still has <c>MustChangePassword = true</c>.</param>
/// <param name="BootstrapSucceeded">True when role seeding and (if configured) Root bootstrap completed without failure.</param>
/// <param name="DiagnosticMessage">Safe non-secret status or failure diagnostic.</param>
/// <param name="EvaluatedAtUtc">UTC timestamp of bootstrap evaluation.</param>
public sealed record IdentityBootstrapReport(
    bool RolesSeeded,
    bool RootUserExists,
    bool RootUserCreatedThisRun,
    bool BootstrapEmailDelivered,
    bool SeedEmailConfigured,
    bool RootMustChangePassword,
    bool BootstrapSucceeded,
    string DiagnosticMessage,
    DateTimeOffset EvaluatedAtUtc);
