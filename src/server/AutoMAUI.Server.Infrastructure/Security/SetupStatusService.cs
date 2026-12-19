using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Infrastructure.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Evaluates the 15-stage progressive first-run setup checklist for AutoMAUI Server without exposing any secrets.
/// </summary>
internal sealed class SetupStatusService(
    ISystemHealthProbe healthProbe,
    IIdentityBootstrapService bootstrapService,
    ITunnelConfigurationService tunnelService,
    IInferenceService inferenceService,
    IOptions<JwtOptions> jwtOptions,
    IOptions<SmtpOptions> smtpOptions,
    IOptions<BootstrapAdminOptions> bootstrapOptions,
    IHostEnvironment hostEnvironment,
    TimeProvider timeProvider) : ISetupStatusService
{
    /// <summary>
    /// Computes the ordered 15-stage progressive setup status report.
    /// </summary>
    public async Task<SetupStatusReport> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var db = await healthProbe.CheckDatabaseAsync(cancellationToken);
        var identity = await healthProbe.CheckIdentityPersistenceAsync(cancellationToken);
        var snapshot = await healthProbe.GetOperationalSnapshotAsync(cancellationToken);
        var bootstrap = bootstrapService.GetLatestReport();
        var tunnel = tunnelService.GetStatus();
        var inferenceStatus = await inferenceService.GetStatusAsync(cancellationToken);

        var jwtKeyValid = JwtTokenGenerator.ResolveSigningKeyBytes(jwtOptions.Value.SigningKey).Length >= 32;
        var smtpConfigured = smtpOptions.Value.IsConfigured;
        var seedConfigured = !string.IsNullOrWhiteSpace(bootstrapOptions.Value.SeedUserEmail);

        var stages = new List<SetupStageStatus>
        {
            Stage(1, "database_connectivity", "SQLite Database Connectivity", db.CanConnect, required: true,
                db.CanConnect ? "Connected to SQLite database." : db.DiagnosticMessage),
            Stage(2, "database_migrations", "EF Core Schema Migrations", db.CanConnect && db.PendingMigrationCount == 0, required: true,
                db.PendingMigrationCount == 0 ? $"All {db.AppliedMigrationCount} migration(s) applied." : $"{db.PendingMigrationCount} pending migration(s)."),
            Stage(3, "jwt_signing_key", "JWT Signing Key Configuration", jwtKeyValid, required: true,
                jwtKeyValid ? "JWT_KEY is configured with at least 256 bits of entropy." : "Configure JWT_KEY (recommended 512-bit Base64) in environment or .env."),
            Stage(4, "smtp_configuration", "SMTP Email Delivery Configuration", smtpConfigured, required: true,
                smtpConfigured ? $"SMTP configured for host '{smtpOptions.Value.Host}:{smtpOptions.Value.Port}'." : "Configure SMTP_HOST, SMTP_PORT, SMTP_USER, and SMTP_PASS."),
            Stage(5, "rbac_roles_seeded", "Canonical RBAC Roles Seeded", identity.IsAccessible && identity.RoleCount >= 8, required: true,
                identity.RoleCount >= 8 ? $"{identity.RoleCount} RBAC roles seeded." : "Run server startup bootstrap to seed canonical RBAC roles."),
            Stage(6, "seed_email_configured", "Bootstrap Root Email Configured", seedConfigured, required: true,
                seedConfigured ? "SEED_USER_EMAIL is configured." : "Set SEED_USER_EMAIL to enable initial Root administrator bootstrap."),
            Stage(7, "root_admin_bootstrapped", "Initial Root Administrator Created", identity.HasRootUser, required: true,
                identity.HasRootUser ? "Root administrator account exists." : (bootstrap?.DiagnosticMessage ?? "Root administrator has not been bootstrapped yet.")),
            Stage(8, "root_password_rotated", "Root Temporary Password Changed", identity.HasRootUser && !identity.RootMustChangePassword, required: true,
                identity.HasRootUser && !identity.RootMustChangePassword
                    ? "Root administrator has replaced the initial temporary password."
                    : "Sign in as Root and call POST /api/v1/auth/change-password to replace the temporary password."),
            Stage(9, "api_keys_provisioned", "Scoped API Keys Created", snapshot.ActiveApiKeyCount > 0, required: false,
                snapshot.ActiveApiKeyCount > 0 ? $"{snapshot.ActiveApiKeyCount} active API key(s) configured." : "Optional: create scoped API keys via POST /api/v1/api-keys."),
            Stage(10, "provider_profiles_configured", "Compute Provider Account Profiles", snapshot.EnabledProviderProfileCount > 0, required: false,
                snapshot.EnabledProviderProfileCount > 0 ? $"{snapshot.EnabledProviderProfileCount} enabled provider profile(s)." : "Optional: add provider account profiles via POST /api/v1/provider-profiles."),
            Stage(11, "cloudflare_named_tunnel", "Cloudflare Named Tunnel", tunnel.IsValid && tunnel.Mode == "NamedTunnel", required: false,
                tunnel.DiagnosticMessage),
            Stage(12, "inference_provider_ready", "GGUF Inference Provider Availability", inferenceStatus.State == InferenceProviderState.Ready, required: false,
                $"Inference provider '{inferenceStatus.ProviderName}' is currently '{inferenceStatus.State}'."),
            Stage(13, "compute_instance_provisioned", "External GPU Instance Provisioned", snapshot.ActiveProvisionedInstanceCount > 0, required: false,
                snapshot.ActiveProvisionedInstanceCount > 0 ? $"{snapshot.ActiveProvisionedInstanceCount} active provisioned instance(s)." : "Optional: provision external GPU compute via POST /api/v1/provision."),
            Stage(14, "custom_manifests_registered", "Custom Action Manifests Registered", snapshot.RegisteredManifestCount > 0, required: false,
                snapshot.RegisteredManifestCount > 0 ? $"{snapshot.RegisteredManifestCount} custom action manifest(s) registered." : "Optional: register custom action manifests via POST /api/v1/manifests."),
            Stage(15, "workflows_authored", "Automation Workflows Authored", snapshot.WorkflowDefinitionCount > 0, required: false,
                snapshot.WorkflowDefinitionCount > 0 ? $"{snapshot.WorkflowDefinitionCount} workflow definition(s) stored." : "Optional: create workflows via POST /api/workflows.")
        };

        var completedCount = stages.Count(static s => s.Completed);
        var requiredStages = stages.Where(static s => s.Required).ToArray();
        var requiredCompleted = requiredStages.Count(static s => s.Completed);

        return new SetupStatusReport(
            hostEnvironment.EnvironmentName,
            completedCount,
            stages.Count,
            requiredCompleted,
            requiredStages.Length,
            IsBaselineOperational: requiredCompleted == requiredStages.Length,
            EvaluatedAtUtc: now,
            Stages: stages);
    }

    /// <summary>
    /// Helper creating a normalized stage status item.
    /// </summary>
    private static SetupStageStatus Stage(int number, string key, string title, bool completed, bool required, string details)
    {
        var status = completed ? "Completed" : required ? "Pending" : "Optional";
        return new SetupStageStatus(number, key, title, completed, required, status, details);
    }
}
