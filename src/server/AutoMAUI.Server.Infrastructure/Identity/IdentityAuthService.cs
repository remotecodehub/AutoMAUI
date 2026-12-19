using System.Collections.Concurrent;
using System.Security.Cryptography;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Identity;

/// <summary>
/// Implements ASP.NET Core Identity registration, email verification, JWT login, email-based 2FA,
/// password recovery/change, and RBAC user administration with Root protection and secret-free audit logging.
/// </summary>
/// <param name="userManager">ASP.NET Core Identity user manager.</param>
/// <param name="roleManager">ASP.NET Core Identity role manager.</param>
/// <param name="jwtTokenGenerator">JWT Bearer token generator.</param>
/// <param name="emailSender">Transactional email sender.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class IdentityAuthService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    JwtTokenGenerator jwtTokenGenerator,
    IEmailSender emailSender,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider) : IAuthService
{
    /// <summary>
    /// Short-lived in-memory store for active single-use email 2FA login challenges.
    /// </summary>
    private static readonly ConcurrentDictionary<string, TwoFactorChallengeRecord> s_pendingChallenges = new(StringComparer.Ordinal);

    /// <summary>
    /// Lifetime of an email 2FA login challenge.
    /// </summary>
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Registers a new user in an unverified state and delivers an email verification token via SMTP.
    /// </summary>
    public async Task<ApplicationResult<string>> RegisterAsync(
        string email,
        string password,
        string? displayName,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email?.Trim() ?? string.Empty;
        var errors = new List<WorkflowValidationError>();

        if (string.IsNullOrWhiteSpace(normalizedEmail) || !normalizedEmail.Contains('@', StringComparison.Ordinal))
        {
            errors.Add(new WorkflowValidationError("AUTH_EMAIL_INVALID", "email", "A valid email address is required."));
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add(new WorkflowValidationError("AUTH_PASSWORD_REQUIRED", "password", "Password is required."));
        }

        if (errors.Count > 0)
        {
            return ApplicationResult<string>.ValidationFailed("Registration failed validation.", errors);
        }

        var existing = await userManager.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            return ApplicationResult<string>.Conflict("An account with this email address already exists.");
        }

        var now = timeProvider.GetUtcNow();
        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(),
            EmailConfirmed = false,
            IsEnabled = true,
            MustChangePassword = false,
            IsSystemAccount = false,
            CreatedAtUtc = now
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            var identityErrors = createResult.Errors
                .Select(static e => new WorkflowValidationError(e.Code, "password", e.Description))
                .ToArray();
            return ApplicationResult<string>.ValidationFailed("Account creation failed Identity validation.", identityErrors);
        }

        // Assign least-privilege Viewer role by default.
        if (await roleManager.RoleExistsAsync(AutoMauiRoles.Viewer))
        {
            await userManager.AddToRoleAsync(user, AutoMauiRoles.Viewer);
        }

        var verificationToken = await userManager.GenerateEmailConfirmationTokenAsync(user);

        try
        {
            var body =
                "Welcome to AutoMAUI Server.\n\n" +
                "Verify your email address using the following verification token before signing in:\n\n" +
                $"Email: {normalizedEmail}\n" +
                $"Verification Token: {verificationToken}\n\n" +
                "Submit this token to POST /api/v1/auth/verify-email.\n";

            await emailSender.SendAsync(
                normalizedEmail,
                EmailTemplateKind.EmailVerification,
                "AutoMAUI Server — Verify Your Email Address",
                body,
                cancellationToken);
        }
        catch (Exception)
        {
            await userManager.DeleteAsync(user);
            return ApplicationResult<string>.RuntimeFailed(
                "Registration could not be completed because the verification email could not be delivered.");
        }

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.registered",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "New user account registered in unverified state and verification email sent.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<string>.Success(user.Id);
    }

    /// <summary>
    /// Verifies a user's email address using an Identity confirmation token without enumerating non-existent accounts.
    /// </summary>
    public async Task<ApplicationResult<bool>> VerifyEmailAsync(
        string email,
        string token,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Invalid or expired verification token.",
                [new WorkflowValidationError("AUTH_VERIFICATION_INVALID", "token", "Verification token is invalid or expired.")]);
        }

        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Invalid or expired verification token.",
                [new WorkflowValidationError("AUTH_VERIFICATION_INVALID", "token", "Verification token is invalid or expired.")]);
        }

        var result = await userManager.ConfirmEmailAsync(user, token.Trim());
        var now = timeProvider.GetUtcNow();

        if (!result.Succeeded)
        {
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.email_verification_failed",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Email verification failed due to invalid or expired token.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<bool>.ValidationFailed(
                "Invalid or expired verification token.",
                [new WorkflowValidationError("AUTH_VERIFICATION_INVALID", "token", "Verification token is invalid or expired.")]);
        }

        user.EmailVerifiedAtUtc = now;
        await userManager.UpdateAsync(user);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.email_verified",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "User email address verified.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Authenticates a user with email and password, enforcing email verification, enabled status, lockout, and optional email 2FA.
    /// </summary>
    public async Task<ApplicationResult<LoginOutcome>> LoginAsync(
        string email,
        string password,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return ApplicationResult<LoginOutcome>.ValidationFailed(
                "Invalid credentials.",
                [new WorkflowValidationError("AUTH_INVALID_CREDENTIALS", "credentials", "Email and password are required.")]);
        }

        var now = timeProvider.GetUtcNow();
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.login_failed",
                    actorUserId: null,
                    targetId: null,
                    succeeded: false,
                    details: "Login failed: invalid credentials.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.ValidationFailed(
                "Invalid email or password.",
                [new WorkflowValidationError("AUTH_INVALID_CREDENTIALS", "credentials", "Invalid email or password.")]);
        }

        if (!user.IsEnabled)
        {
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.login_blocked_disabled",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Login rejected because account is disabled.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.Conflict("Account is disabled.");
        }

        if (!user.EmailConfirmed)
        {
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.login_blocked_unverified",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Login rejected because email address is not verified.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.Conflict("Email address must be verified before signing in.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.login_locked_out",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Login rejected because account is temporarily locked out.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.Conflict("Account is temporarily locked due to repeated failed login attempts.");
        }

        var validPassword = await userManager.CheckPasswordAsync(user, password);
        if (!validPassword)
        {
            await userManager.AccessFailedAsync(user);
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.login_failed",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Login failed: invalid password.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.ValidationFailed(
                "Invalid email or password.",
                [new WorkflowValidationError("AUTH_INVALID_CREDENTIALS", "credentials", "Invalid email or password.")]);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        if (user.TwoFactorEnabled)
        {
            PruneExpiredChallenges(now);
            var otpCode = await userManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);
            var challengeToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            s_pendingChallenges[challengeToken] = new TwoFactorChallengeRecord(user.Id, now.Add(ChallengeLifetime));

            try
            {
                var body =
                    "Your AutoMAUI Server two-factor authentication login code is:\n\n" +
                    $"Code: {otpCode}\n\n" +
                    "This one-time code expires shortly. If you did not attempt to sign in, change your password immediately.\n";

                await emailSender.SendAsync(
                    user.Email!,
                    EmailTemplateKind.TwoFactorLoginCode,
                    "AutoMAUI Server — Your Sign-In Verification Code",
                    body,
                    cancellationToken);
            }
            catch (Exception)
            {
                s_pendingChallenges.TryRemove(challengeToken, out _);
                return ApplicationResult<LoginOutcome>.RuntimeFailed(
                    "Unable to deliver two-factor authentication code via SMTP.");
            }

            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.2fa_challenge_issued",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: true,
                    details: "Email-based two-factor login challenge issued.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<LoginOutcome>.Success(
                new LoginOutcome(RequiresTwoFactor: true, TwoFactorChallengeToken: challengeToken));
        }

        var token = await IssueJwtForUserAsync(user, now, ipAddress, cancellationToken);
        return ApplicationResult<LoginOutcome>.Success(new LoginOutcome(RequiresTwoFactor: false, Token: token));
    }

    /// <summary>
    /// Completes an email-based 2FA login challenge using the challenge token and one-time email code.
    /// </summary>
    public async Task<ApplicationResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(
        string challengeToken,
        string code,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        PruneExpiredChallenges(now);

        if (string.IsNullOrWhiteSpace(challengeToken) ||
            string.IsNullOrWhiteSpace(code) ||
            !s_pendingChallenges.TryGetValue(challengeToken.Trim(), out var challenge) ||
            challenge.ExpiresAtUtc <= now)
        {
            return ApplicationResult<AuthTokenResult>.ValidationFailed(
                "Invalid or expired two-factor challenge.",
                [new WorkflowValidationError("AUTH_2FA_INVALID", "code", "Two-factor challenge or code is invalid or expired.")]);
        }

        var user = await userManager.FindByIdAsync(challenge.UserId);
        if (user is null || !user.IsEnabled || !user.EmailConfirmed)
        {
            s_pendingChallenges.TryRemove(challengeToken.Trim(), out _);
            return ApplicationResult<AuthTokenResult>.Conflict("Account is unavailable.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return ApplicationResult<AuthTokenResult>.Conflict("Account is temporarily locked due to repeated failed attempts.");
        }

        var validCode = await userManager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider, code.Trim());
        if (!validCode)
        {
            await userManager.AccessFailedAsync(user);
            await auditRepository.AddAsync(
                SecurityAuditEntry.Create(
                    "auth.2fa_login_failed",
                    actorUserId: user.Id,
                    targetId: user.Id,
                    succeeded: false,
                    details: "Two-factor email verification code was invalid.",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<AuthTokenResult>.ValidationFailed(
                "Invalid two-factor verification code.",
                [new WorkflowValidationError("AUTH_2FA_INVALID", "code", "The provided two-factor code is invalid or expired.")]);
        }

        s_pendingChallenges.TryRemove(challengeToken.Trim(), out _);
        await userManager.ResetAccessFailedCountAsync(user);

        var token = await IssueJwtForUserAsync(user, now, ipAddress, cancellationToken);
        return ApplicationResult<AuthTokenResult>.Success(token);
    }

    /// <summary>
    /// Sends an email OTP code to confirm enabling email-based two-factor authentication.
    /// </summary>
    public async Task<ApplicationResult<bool>> RequestTwoFactorActivationAsync(
        string userId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ApplicationResult<bool>.NotFound("User account was not found.");
        }

        if (!user.EmailConfirmed)
        {
            return ApplicationResult<bool>.Conflict("Email address must be verified before enabling two-factor authentication.");
        }

        var code = await userManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);
        var body =
            "Use the following confirmation code to enable email-based two-factor authentication on your AutoMAUI Server account:\n\n" +
            $"Activation Code: {code}\n\n" +
            "Submit this code to POST /api/v1/auth/2fa/confirm.\n";

        try
        {
            await emailSender.SendAsync(
                user.Email!,
                EmailTemplateKind.TwoFactorActivationCode,
                "AutoMAUI Server — Confirm Two-Factor Authentication",
                body,
                cancellationToken);
        }
        catch (Exception)
        {
            return ApplicationResult<bool>.RuntimeFailed("Failed to send two-factor activation code via SMTP.");
        }

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.2fa_activation_requested",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "Email-based two-factor authentication activation code sent.",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Confirms the email OTP code and enables email-based 2FA on the user's account.
    /// </summary>
    public async Task<ApplicationResult<bool>> ConfirmTwoFactorActivationAsync(
        string userId,
        string code,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ApplicationResult<bool>.NotFound("User account was not found.");
        }

        if (string.IsNullOrWhiteSpace(code) ||
            !await userManager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider, code.Trim()))
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Invalid two-factor activation code.",
                [new WorkflowValidationError("AUTH_2FA_ACTIVATION_INVALID", "code", "The activation code is invalid or expired.")]);
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.2fa_enabled",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "Email-based two-factor authentication enabled.",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Disables email-based 2FA after re-authenticating with the user's current password.
    /// </summary>
    public async Task<ApplicationResult<bool>> DisableTwoFactorAsync(
        string userId,
        string currentPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ApplicationResult<bool>.NotFound("User account was not found.");
        }

        if (string.IsNullOrWhiteSpace(currentPassword) || !await userManager.CheckPasswordAsync(user, currentPassword))
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Current password verification failed.",
                [new WorkflowValidationError("AUTH_INVALID_PASSWORD", "currentPassword", "Current password is incorrect.")]);
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.2fa_disabled",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "Email-based two-factor authentication disabled after password re-verification.",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Initiates password recovery while never disclosing whether an email address is registered.
    /// </summary>
    public async Task<ApplicationResult<bool>> ForgotPasswordAsync(
        string email,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        if (!string.IsNullOrWhiteSpace(email))
        {
            var user = await userManager.FindByEmailAsync(email.Trim());
            if (user is not null && user.IsEnabled && user.EmailConfirmed)
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
                try
                {
                    var body =
                        "A password recovery request was submitted for your AutoMAUI Server account.\n\n" +
                        $"Password Reset Token: {resetToken}\n\n" +
                        "Submit this token with your new password to POST /api/v1/auth/reset-password.\n" +
                        "If you did not request this, you may safely ignore this email.\n";

                    await emailSender.SendAsync(
                        user.Email!,
                        EmailTemplateKind.PasswordRecovery,
                        "AutoMAUI Server — Password Recovery",
                        body,
                        cancellationToken);

                    await auditRepository.AddAsync(
                        SecurityAuditEntry.Create(
                            "auth.password_recovery_sent",
                            actorUserId: user.Id,
                            targetId: user.Id,
                            succeeded: true,
                            details: "Password recovery email dispatched.",
                            ipAddress,
                            now),
                        cancellationToken);
                }
                catch (Exception)
                {
                    // Do not leak account existence or internal SMTP failures to anonymous callers.
                    await auditRepository.AddAsync(
                        SecurityAuditEntry.Create(
                            "auth.password_recovery_failed",
                            actorUserId: user.Id,
                            targetId: user.Id,
                            succeeded: false,
                            details: "Password recovery email delivery failed.",
                            ipAddress,
                            now),
                        cancellationToken);
                }
            }
        }

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Completes a password reset using an Identity reset token.
    /// </summary>
    public async Task<ApplicationResult<bool>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(newPassword))
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Invalid password reset request.",
                [new WorkflowValidationError("AUTH_RESET_INVALID", "token", "Email, reset token, and new password are required.")]);
        }

        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return ApplicationResult<bool>.ValidationFailed(
                "Invalid or expired password reset token.",
                [new WorkflowValidationError("AUTH_RESET_INVALID", "token", "Password reset token is invalid or expired.")]);
        }

        var result = await userManager.ResetPasswordAsync(user, token.Trim(), newPassword);
        var now = timeProvider.GetUtcNow();
        if (!result.Succeeded)
        {
            var errs = result.Errors
                .Select(static e => new WorkflowValidationError(e.Code, "newPassword", e.Description))
                .ToArray();
            return ApplicationResult<bool>.ValidationFailed("Password reset failed.", errs);
        }

        user.MustChangePassword = false;
        user.LastPasswordChangeAtUtc = now;
        await userManager.UpdateAsync(user);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.password_reset",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "User password reset successfully.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Changes the authenticated user's password and clears <c>MustChangePassword</c>.
    /// </summary>
    public async Task<ApplicationResult<bool>> ChangePasswordAsync(
        string userId,
        string currentPassword,
        string newPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ApplicationResult<bool>.NotFound("User account was not found.");
        }

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        var now = timeProvider.GetUtcNow();
        if (!result.Succeeded)
        {
            var errs = result.Errors
                .Select(static e => new WorkflowValidationError(e.Code, "password", e.Description))
                .ToArray();
            return ApplicationResult<bool>.ValidationFailed("Password change failed.", errs);
        }

        user.MustChangePassword = false;
        user.LastPasswordChangeAtUtc = now;
        await userManager.UpdateAsync(user);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.password_changed",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: "User changed password and cleared MustChangePassword.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<bool>.Success(true);
    }

    /// <summary>
    /// Retrieves a non-secret summary for the specified user.
    /// </summary>
    public async Task<ApplicationResult<UserSummary>> GetUserAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ApplicationResult<UserSummary>.NotFound("User account was not found.");
        }

        var roles = await userManager.GetRolesAsync(user);
        return ApplicationResult<UserSummary>.Success(MapToSummary(user, roles));
    }

    /// <summary>
    /// Lists all registered users for authorized administrators.
    /// </summary>
    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await userManager.Users.AsNoTracking().ToListAsync(cancellationToken);
        var summaries = new List<UserSummary>(users.Count);

        foreach (var user in users.OrderBy(static u => u.CreatedAtUtc))
        {
            var roles = await userManager.GetRolesAsync(user);
            summaries.Add(MapToSummary(user, roles));
        }

        return summaries;
    }

    /// <summary>
    /// Replaces a target user's roles while protecting Root accounts against demotion/removal and preventing privilege escalation.
    /// </summary>
    public async Task<ApplicationResult<UserSummary>> AssignRolesAsync(
        string actorUserId,
        bool actorIsRoot,
        string targetUserId,
        IReadOnlyList<string> roles,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var target = await userManager.FindByIdAsync(targetUserId);
        if (target is null)
        {
            return ApplicationResult<UserSummary>.NotFound($"User '{targetUserId}' was not found.");
        }

        var normalizedRoles = (roles ?? [])
            .Where(static r => !string.IsNullOrWhiteSpace(r))
            .Select(static r => r.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (normalizedRoles.Length == 0)
        {
            return ApplicationResult<UserSummary>.ValidationFailed(
                "At least one role must be assigned.",
                [new WorkflowValidationError("RBAC_ROLES_REQUIRED", "roles", "At least one valid RBAC role is required.")]);
        }

        foreach (var roleName in normalizedRoles)
        {
            if (!AutoMauiRoles.All.Contains(roleName, StringComparer.Ordinal))
            {
                return ApplicationResult<UserSummary>.ValidationFailed(
                    $"Unknown RBAC role '{roleName}'.",
                    [new WorkflowValidationError("RBAC_ROLE_UNKNOWN", "roles", $"Role '{roleName}' is not a valid AutoMAUI RBAC role.")]);
            }
        }

        var currentRoles = await userManager.GetRolesAsync(target);
        var targetIsRoot = currentRoles.Contains(AutoMauiRoles.Root, StringComparer.Ordinal);
        var requestedRoot = normalizedRoles.Contains(AutoMauiRoles.Root, StringComparer.Ordinal);

        if (targetIsRoot && !requestedRoot)
        {
            return ApplicationResult<UserSummary>.Conflict(
                "The Root role cannot be removed or demoted through ordinary administrative endpoints.");
        }

        if (requestedRoot && !actorIsRoot)
        {
            return ApplicationResult<UserSummary>.Conflict(
                "Only an existing Root administrator may assign the Root role.");
        }

        var rolesToRemove = currentRoles.Except(normalizedRoles, StringComparer.Ordinal).ToArray();
        var rolesToAdd = normalizedRoles.Except(currentRoles, StringComparer.Ordinal).ToArray();

        if (rolesToRemove.Length > 0)
        {
            await userManager.RemoveFromRolesAsync(target, rolesToRemove);
        }

        if (rolesToAdd.Length > 0)
        {
            await userManager.AddToRolesAsync(target, rolesToAdd);
        }

        var updatedRoles = await userManager.GetRolesAsync(target);
        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "rbac.roles_assigned",
                actorUserId: actorUserId,
                targetId: target.Id,
                succeeded: true,
                details: $"Updated roles for user '{target.Id}' to [{string.Join(", ", updatedRoles)}].",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<UserSummary>.Success(MapToSummary(target, updatedRoles));
    }

    /// <summary>
    /// Enables or disables a target user account while preventing disabling Root accounts.
    /// </summary>
    public async Task<ApplicationResult<UserSummary>> SetUserEnabledAsync(
        string actorUserId,
        string targetUserId,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var target = await userManager.FindByIdAsync(targetUserId);
        if (target is null)
        {
            return ApplicationResult<UserSummary>.NotFound($"User '{targetUserId}' was not found.");
        }

        var roles = await userManager.GetRolesAsync(target);
        if (!isEnabled && roles.Contains(AutoMauiRoles.Root, StringComparer.Ordinal))
        {
            return ApplicationResult<UserSummary>.Conflict(
                "A Root administrator account cannot be disabled through ordinary administrative endpoints.");
        }

        target.IsEnabled = isEnabled;
        await userManager.UpdateAsync(target);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                isEnabled ? "rbac.user_enabled" : "rbac.user_disabled",
                actorUserId: actorUserId,
                targetId: target.Id,
                succeeded: true,
                details: $"Set IsEnabled={isEnabled} for user '{target.Id}'.",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<UserSummary>.Success(MapToSummary(target, roles));
    }

    /// <summary>
    /// Resolves effective roles/permissions, updates <c>LastLoginAtUtc</c>, records audit, and signs a JWT access token.
    /// </summary>
    private async Task<AuthTokenResult> IssueJwtForUserAsync(
        ApplicationUser user,
        DateTimeOffset now,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        user.LastLoginAtUtc = now;
        await userManager.UpdateAsync(user);

        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var permissionSet = new HashSet<string>(StringComparer.Ordinal);

        foreach (var roleName in roles)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is not null)
            {
                var roleClaims = await roleManager.GetClaimsAsync(role);
                foreach (var claim in roleClaims)
                {
                    if (string.Equals(claim.Type, AutoMauiPermissions.ClaimType, StringComparison.Ordinal))
                    {
                        permissionSet.Add(claim.Value);
                    }
                }
            }

            // Ensure Root always holds every canonical permission even if new permissions are added.
            foreach (var defaultPerm in AutoMauiPermissions.GetDefaultPermissionsForRole(roleName))
            {
                permissionSet.Add(defaultPerm);
            }
        }

        var userClaims = await userManager.GetClaimsAsync(user);
        foreach (var claim in userClaims)
        {
            if (string.Equals(claim.Type, AutoMauiPermissions.ClaimType, StringComparison.Ordinal))
            {
                permissionSet.Add(claim.Value);
            }
        }

        var permissions = permissionSet.OrderBy(static p => p, StringComparer.Ordinal).ToArray();
        var token = jwtTokenGenerator.Generate(user, roles, permissions);

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "auth.login_succeeded",
                actorUserId: user.Id,
                targetId: user.Id,
                succeeded: true,
                details: $"User authenticated via JWT Bearer (roles: {string.Join(", ", roles)}).",
                ipAddress,
                now),
            cancellationToken);

        return token;
    }

    /// <summary>
    /// Maps an <see cref="ApplicationUser"/> and its roles to a non-secret <see cref="UserSummary"/>.
    /// </summary>
    private static UserSummary MapToSummary(ApplicationUser user, IList<string> roles)
    {
        return new UserSummary(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.EmailConfirmed,
            user.TwoFactorEnabled,
            user.IsEnabled,
            user.MustChangePassword,
            user.IsSystemAccount,
            roles.ToArray(),
            user.CreatedAtUtc,
            user.LastLoginAtUtc);
    }

    /// <summary>
    /// Removes expired two-factor challenges from memory.
    /// </summary>
    private static void PruneExpiredChallenges(DateTimeOffset now)
    {
        foreach (var pair in s_pendingChallenges)
        {
            if (pair.Value.ExpiresAtUtc <= now)
            {
                s_pendingChallenges.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// In-memory record representing an active single-use email 2FA login challenge.
    /// </summary>
    private sealed record TwoFactorChallengeRecord(string UserId, DateTimeOffset ExpiresAtUtc);
}
