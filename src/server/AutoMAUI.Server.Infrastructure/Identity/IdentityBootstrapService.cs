using System.Security.Claims;
using System.Security.Cryptography;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Identity;

/// <summary>
/// Idempotent startup service that ensures all canonical RBAC roles and permission claims exist
/// and creates the initial Root administrator on first run using <c>SEED_USER_EMAIL</c> and a CSPRNG temporary password delivered via SMTP.
/// Never logs the temporary password and never recreates or resets an existing Root administrator.
/// </summary>
/// <param name="roleManager">ASP.NET Core Identity role manager.</param>
/// <param name="userManager">ASP.NET Core Identity user manager.</param>
/// <param name="emailSender">Transactional email sender.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="bootstrapOptions">Bootstrap administrator options.</param>
/// <param name="timeProvider">UTC time provider.</param>
/// <param name="logger">Structured logger.</param>
internal sealed class IdentityBootstrapService(
    RoleManager<IdentityRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    ISecurityAuditRepository auditRepository,
    IOptions<BootstrapAdminOptions> bootstrapOptions,
    TimeProvider timeProvider,
    ILogger<IdentityBootstrapService> logger) : IIdentityBootstrapService
{
    /// <summary>
    /// Cached latest bootstrap status report for health checks and progressive setup status.
    /// </summary>
    private static IdentityBootstrapReport? s_latestReport;

    /// <summary>
    /// Ensures all canonical roles/claims exist and performs idempotent first-run Root user bootstrap.
    /// </summary>
    public async Task<IdentityBootstrapReport> BootstrapAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        // 1. Seed all canonical roles and their default permission claims idempotently.
        foreach (var roleName in AutoMauiRoles.All)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                role = new IdentityRole(roleName);
                var createRoleResult = await roleManager.CreateAsync(role);
                if (!createRoleResult.Succeeded)
                {
                    var failure = new IdentityBootstrapReport(
                        RolesSeeded: false,
                        RootUserExists: false,
                        RootUserCreatedThisRun: false,
                        BootstrapEmailDelivered: false,
                        SeedEmailConfigured: !string.IsNullOrWhiteSpace(bootstrapOptions.Value.SeedUserEmail),
                        RootMustChangePassword: false,
                        BootstrapSucceeded: false,
                        DiagnosticMessage: $"Failed to seed RBAC role '{roleName}'.",
                        EvaluatedAtUtc: now);
                    s_latestReport = failure;
                    return failure;
                }
            }

            var existingClaims = await roleManager.GetClaimsAsync(role);
            var existingPermissions = existingClaims
                .Where(static c => string.Equals(c.Type, AutoMauiPermissions.ClaimType, StringComparison.Ordinal))
                .Select(static c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var permission in AutoMauiPermissions.GetDefaultPermissionsForRole(roleName))
            {
                if (!existingPermissions.Contains(permission))
                {
                    await roleManager.AddClaimAsync(role, new Claim(AutoMauiPermissions.ClaimType, permission));
                }
            }
        }

        // 2. Check if any Root administrator already exists (idempotency guard).
        var existingRootUsers = await userManager.GetUsersInRoleAsync(AutoMauiRoles.Root);
        var seedEmail = bootstrapOptions.Value.SeedUserEmail?.Trim();
        var seedEmailConfigured = !string.IsNullOrWhiteSpace(seedEmail);

        if (existingRootUsers.Count > 0)
        {
            var anyMustChange = existingRootUsers.Any(static u => u.MustChangePassword);
            var existingReport = new IdentityBootstrapReport(
                RolesSeeded: true,
                RootUserExists: true,
                RootUserCreatedThisRun: false,
                BootstrapEmailDelivered: true,
                SeedEmailConfigured: seedEmailConfigured,
                RootMustChangePassword: anyMustChange,
                BootstrapSucceeded: true,
                DiagnosticMessage: "Root administrator already exists; bootstrap skipped idempotently.",
                EvaluatedAtUtc: now);
            s_latestReport = existingReport;
            return existingReport;
        }

        if (!seedEmailConfigured)
        {
            var pendingReport = new IdentityBootstrapReport(
                RolesSeeded: true,
                RootUserExists: false,
                RootUserCreatedThisRun: false,
                BootstrapEmailDelivered: false,
                SeedEmailConfigured: false,
                RootMustChangePassword: false,
                BootstrapSucceeded: true,
                DiagnosticMessage: "RBAC roles seeded. Set SEED_USER_EMAIL and SMTP credentials to bootstrap the initial Root administrator.",
                EvaluatedAtUtc: now);
            s_latestReport = pendingReport;
            logger.LogWarning("SEED_USER_EMAIL is not configured; initial Root administrator was not created.");
            return pendingReport;
        }

        // 3. Create initial Root administrator with CSPRNG temporary password.
        var temporaryPassword = GenerateSecureTemporaryPassword();
        var rootUser = new ApplicationUser
        {
            UserName = seedEmail,
            Email = seedEmail,
            DisplayName = "AutoMAUI Root Administrator",
            EmailConfirmed = true,
            EmailVerifiedAtUtc = now,
            IsEnabled = true,
            MustChangePassword = true,
            IsSystemAccount = true,
            CreatedAtUtc = now
        };

        var createUserResult = await userManager.CreateAsync(rootUser, temporaryPassword);
        if (!createUserResult.Succeeded)
        {
            var failedCreate = new IdentityBootstrapReport(
                RolesSeeded: true,
                RootUserExists: false,
                RootUserCreatedThisRun: false,
                BootstrapEmailDelivered: false,
                SeedEmailConfigured: true,
                RootMustChangePassword: false,
                BootstrapSucceeded: false,
                DiagnosticMessage: "Failed to create initial Root administrator account.",
                EvaluatedAtUtc: now);
            s_latestReport = failedCreate;
            return failedCreate;
        }

        var addRoleResult = await userManager.AddToRoleAsync(rootUser, AutoMauiRoles.Root);
        if (!addRoleResult.Succeeded)
        {
            await userManager.DeleteAsync(rootUser);
            var failedRole = new IdentityBootstrapReport(
                RolesSeeded: true,
                RootUserExists: false,
                RootUserCreatedThisRun: false,
                BootstrapEmailDelivered: false,
                SeedEmailConfigured: true,
                RootMustChangePassword: false,
                BootstrapSucceeded: false,
                DiagnosticMessage: "Failed to assign Root role to initial bootstrap administrator.",
                EvaluatedAtUtc: now);
            s_latestReport = failedRole;
            return failedRole;
        }

        // 4. Deliver temporary password exclusively through configured SMTP (never log it).
        var delivered = false;
        try
        {
            var body =
                "Welcome to AutoMAUI Server.\n\n" +
                "An initial Root administrator account has been created for this server instance.\n\n" +
                $"Account Email: {seedEmail}\n" +
                $"Temporary Password: {temporaryPassword}\n\n" +
                "Security notice:\n" +
                "- You must change this temporary password immediately after signing in via POST /api/v1/auth/change-password.\n" +
                "- This temporary password is not stored in plaintext and will not be displayed in server logs.\n";

            await emailSender.SendAsync(
                seedEmail!,
                EmailTemplateKind.BootstrapAdminTemporaryPassword,
                "AutoMAUI Server — Initial Root Administrator Credentials",
                body,
                cancellationToken);
            delivered = true;
        }
        catch (Exception) when (bootstrapOptions.Value.RequireEmailDeliveryOnBootstrap)
        {
            // Roll back the newly created Root user so an uncommunicated account is not left orphaned.
            await userManager.DeleteAsync(rootUser);
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "identity.bootstrap.root_failed",
                    actorUserId: "system",
                    targetId: rootUser.Id,
                    succeeded: false,
                    details: "Initial Root bootstrap aborted because SMTP email delivery failed.",
                    ipAddress: null,
                    occurredAtUtc: now),
                CancellationToken.None);

            var failedEmail = new IdentityBootstrapReport(
                RolesSeeded: true,
                RootUserExists: false,
                RootUserCreatedThisRun: false,
                BootstrapEmailDelivered: false,
                SeedEmailConfigured: true,
                RootMustChangePassword: false,
                BootstrapSucceeded: false,
                DiagnosticMessage: "Initial Root bootstrap failed: SMTP delivery of the temporary password did not succeed.",
                EvaluatedAtUtc: now);
            s_latestReport = failedEmail;
            logger.LogError("Initial Root administrator bootstrap failed because SMTP delivery failed. Verify SMTP_HOST, SMTP_PORT, SMTP_USER, and SMTP_PASS.");
            return failedEmail;
        }

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "identity.bootstrap.root_created",
                actorUserId: "system",
                targetId: rootUser.Id,
                succeeded: true,
                details: "Initial Root administrator account created and temporary password delivered via SMTP.",
                ipAddress: null,
                occurredAtUtc: now),
            cancellationToken);

        logger.LogInformation("Initial Root administrator account bootstrapped successfully and credentials sent via SMTP.");

        var report = new IdentityBootstrapReport(
            RolesSeeded: true,
            RootUserExists: true,
            RootUserCreatedThisRun: true,
            BootstrapEmailDelivered: delivered,
            SeedEmailConfigured: true,
            RootMustChangePassword: true,
            BootstrapSucceeded: true,
            DiagnosticMessage: "Initial Root administrator created and temporary password delivered via SMTP.",
            EvaluatedAtUtc: now);
        s_latestReport = report;
        return report;
    }

    /// <summary>
    /// Returns the most recently evaluated bootstrap status report.
    /// </summary>
    public IdentityBootstrapReport? GetLatestReport() => s_latestReport;

    /// <summary>
    /// Generates a cryptographically strong 24-character temporary password guaranteed to satisfy uppercase, lowercase, digit, and symbol complexity.
    /// </summary>
    private static string GenerateSecureTemporaryPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "!@#$%^&*-_=+";
        const string all = upper + lower + digits + symbols;

        Span<char> buffer = stackalloc char[24];
        buffer[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        buffer[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        buffer[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        buffer[3] = symbols[RandomNumberGenerator.GetInt32(symbols.Length)];

        for (var i = 4; i < buffer.Length; i++)
        {
            buffer[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        }

        // Fisher-Yates shuffle with CSPRNG
        for (var i = buffer.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
        }

        return new string(buffer);
    }
}
