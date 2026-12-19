using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end offline integration tests validating ASP.NET Core Identity, email verification,
/// JWT Bearer authentication, email-based 2FA, lockout, password recovery/change, idempotent Root bootstrap,
/// RBAC policy enforcement, Root protection, and scoped SHA-256 API keys.
/// </summary>
public sealed partial class IdentityRbacAndBootstrapTests
{
    [GeneratedRegex(@"Temporary Password:\s*(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex TempPasswordRegex();

    [GeneratedRegex(@"Verification Token:\s*(.+)", RegexOptions.CultureInvariant)]
    private static partial Regex VerificationTokenRegex();

    [GeneratedRegex(@"(?:Activation Code|Code):\s*(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex OtpCodeRegex();

    [GeneratedRegex(@"Password Reset Token:\s*(.+)", RegexOptions.CultureInvariant)]
    private static partial Regex ResetTokenRegex();

    /// <summary>
    /// Verifies idempotent first-run Root bootstrap, temporary password delivery, password change clearing MustChangePassword,
    /// and that repeated bootstrap runs never recreate or reset the Root account.
    /// </summary>
    [Fact]
    public async Task Bootstrap_CreatesRootOnce_DeliversTempPassword_AndClearsMustChangePasswordOnChange()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root-admin@automaui.local"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();

        var bootstrapEmail = Assert.Single(
            factory.EmailSender.SentEmails,
            e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);

        Assert.Equal("root-admin@automaui.local", bootstrapEmail.RecipientEmail);
        var tempPassword = TempPasswordRegex().Match(bootstrapEmail.PlainTextBody).Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(tempPassword));

        // Running bootstrap a second time must be idempotent and send no new email.
        using (var scope = factory.Services.CreateScope())
        {
            var bootstrapService = scope.ServiceProvider.GetRequiredService<IIdentityBootstrapService>();
            var secondReport = await bootstrapService.BootstrapAsync();
            Assert.True(secondReport.BootstrapSucceeded);
            Assert.True(secondReport.RootUserExists);
            Assert.False(secondReport.RootUserCreatedThisRun);
        }

        Assert.Single(factory.EmailSender.SentEmails, e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);

        // Login with temporary password succeeds and reports MustChangePassword = true.
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "root-admin@automaui.local",
            password = tempPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var outcome = await loginResp.Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(outcome);
        Assert.False(outcome.RequiresTwoFactor);
        Assert.NotNull(outcome.Token);
        Assert.True(outcome.Token.MustChangePassword);
        Assert.Contains(AutoMauiRoles.Root, outcome.Token.Roles);

        // Change password clears MustChangePassword.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outcome.Token.AccessToken);
        var changeResp = await client.PostAsJsonAsync("/api/v1/auth/change-password", new
        {
            currentPassword = tempPassword,
            newPassword = "NewRoot!Password2026#"
        });
        Assert.Equal(HttpStatusCode.OK, changeResp.StatusCode);

        var meResp = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
        var me = await meResp.Content.ReadFromJsonAsync<UserSummary>();
        Assert.NotNull(me);
        Assert.False(me.MustChangePassword);
    }

    /// <summary>
    /// Verifies that if SMTP delivery fails during first-run Root bootstrap, the operation fails cleanly and rolls back the user.
    /// </summary>
    [Fact]
    public async Task Bootstrap_WhenSmtpDeliveryFails_RollsBackRootAndReportsFailure()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "failed-root@automaui.local"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        factory.EmailSender.SimulateFailure = true;
        using var _ = factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var bootstrapService = scope.ServiceProvider.GetRequiredService<IIdentityBootstrapService>();
        var report = bootstrapService.GetLatestReport();
        Assert.NotNull(report);
        Assert.False(report.BootstrapSucceeded);
        Assert.False(report.RootUserExists);
        Assert.False(report.BootstrapEmailDelivered);
    }

    /// <summary>
    /// Verifies registration -> unverified login rejection -> email verification -> JWT login -> email 2FA activation -> 2FA login -> 2FA disable -> password recovery.
    /// </summary>
    [Fact]
    public async Task AuthLifecycle_RegistrationVerificationTwoFactorAndPasswordRecovery_WorkEndToEnd()
    {
        await using var factory = new TestServerFactory("Production", enforceRealAuth: true);
        using var client = factory.CreateClient();

        const string email = "operator@automaui.local";
        const string password = "Strong!Password2026#";

        // 1. Register
        var regResp = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password, displayName = "Test Operator" });
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);

        // 2. Unverified login rejected
        var unverifiedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Conflict, unverifiedLogin.StatusCode);

        // 3. Verify email using token sent via fake SMTP
        var verifyMail = Assert.Single(factory.EmailSender.SentEmails, e => e.TemplateKind == EmailTemplateKind.EmailVerification);
        var verifyToken = VerificationTokenRegex().Match(verifyMail.PlainTextBody).Groups[1].Value.Trim();

        var verifyResp = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, token = verifyToken });
        Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);

        // 4. Login issues JWT
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginOutcome = await loginResp.Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(loginOutcome?.Token);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginOutcome.Token.AccessToken);

        // 5. Request & confirm email-based 2FA activation
        var req2fa = await client.PostAsync("/api/v1/auth/2fa/request", content: null);
        Assert.Equal(HttpStatusCode.OK, req2fa.StatusCode);

        var activationMail = factory.EmailSender.SentEmails.Last(e => e.TemplateKind == EmailTemplateKind.TwoFactorActivationCode);
        var activationCode = OtpCodeRegex().Match(activationMail.PlainTextBody).Groups[1].Value;

        var confirm2fa = await client.PostAsJsonAsync("/api/v1/auth/2fa/confirm", new { code = activationCode });
        Assert.Equal(HttpStatusCode.OK, confirm2fa.StatusCode);

        // 6. Next login requires 2FA challenge
        client.DefaultRequestHeaders.Authorization = null;
        var login2faResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login2faResp.StatusCode);
        var challengeOutcome = await login2faResp.Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(challengeOutcome);
        Assert.True(challengeOutcome.RequiresTwoFactor);
        Assert.False(string.IsNullOrWhiteSpace(challengeOutcome.TwoFactorChallengeToken));

        var otpMail = factory.EmailSender.SentEmails.Last(e => e.TemplateKind == EmailTemplateKind.TwoFactorLoginCode);
        var loginCode = OtpCodeRegex().Match(otpMail.PlainTextBody).Groups[1].Value;

        var finish2faResp = await client.PostAsJsonAsync("/api/v1/auth/2fa/login-confirm", new
        {
            challengeToken = challengeOutcome.TwoFactorChallengeToken,
            code = loginCode
        });
        Assert.Equal(HttpStatusCode.OK, finish2faResp.StatusCode);
        var finalToken = await finish2faResp.Content.ReadFromJsonAsync<AuthTokenResult>();
        Assert.NotNull(finalToken);
        Assert.False(string.IsNullOrWhiteSpace(finalToken.AccessToken));

        // 7. Disable 2FA requires valid current password
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", finalToken.AccessToken);
        var badDisable = await client.PostAsJsonAsync("/api/v1/auth/2fa/disable", new { currentPassword = "Wrong!Password999" });
        Assert.Equal(HttpStatusCode.BadRequest, badDisable.StatusCode);

        var goodDisable = await client.PostAsJsonAsync("/api/v1/auth/2fa/disable", new { currentPassword = password });
        Assert.Equal(HttpStatusCode.OK, goodDisable.StatusCode);

        // 8. Forgot & reset password (non-enumerating for unknown emails too)
        client.DefaultRequestHeaders.Authorization = null;
        var unknownForgot = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "nobody@automaui.local" });
        Assert.Equal(HttpStatusCode.OK, unknownForgot.StatusCode);

        var knownForgot = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, knownForgot.StatusCode);

        var resetMail = factory.EmailSender.SentEmails.Last(e => e.TemplateKind == EmailTemplateKind.PasswordRecovery);
        var resetToken = ResetTokenRegex().Match(resetMail.PlainTextBody).Groups[1].Value.Trim();

        const string newPassword = "Reset!Password2026#";
        var resetResp = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new { email, token = resetToken, newPassword });
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);

        var postResetLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = newPassword });
        Assert.Equal(HttpStatusCode.OK, postResetLogin.StatusCode);
    }

    /// <summary>
    /// Verifies RBAC enforcement (401 unauthenticated, 403 Viewer on admin routes), Root protection against demotion/disabling,
    /// and scoped API key creation, authentication, scope enforcement, and immediate revocation.
    /// </summary>
    [Fact]
    public async Task RbacRootProtectionAndScopedApiKeys_AreStrictlyEnforced()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root@automaui.local"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();

        // 1. Unauthenticated request to protected endpoint returns 401.
        var unauthResp = await client.GetAsync("/api/workflows");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        // 2. Authenticate as Root.
        var bootstrapEmail = factory.EmailSender.SentEmails.Single(e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);
        var rootTempPassword = TempPasswordRegex().Match(bootstrapEmail.PlainTextBody).Groups[1].Value;
        var rootLogin = await (await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "root@automaui.local",
            password = rootTempPassword
        })).Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(rootLogin?.Token);
        var rootJwt = rootLogin.Token.AccessToken;
        var rootUserId = rootLogin.Token.UserId;

        // 3. Register and verify a standard user (defaults to Viewer).
        const string userEmail = "viewer@automaui.local";
        const string userPass = "Viewer!Password2026#";
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email = userEmail, password = userPass });
        var vToken = VerificationTokenRegex().Match(
            factory.EmailSender.SentEmails.Last(e => e.TemplateKind == EmailTemplateKind.EmailVerification).PlainTextBody).Groups[1].Value.Trim();
        await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = userEmail, token = vToken });

        var viewerLogin = await (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = userEmail, password = userPass }))
            .Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(viewerLogin?.Token);
        var viewerUserId = viewerLogin.Token.UserId;

        // Viewer can read workflows (200) but cannot access users list (403).
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerLogin.Token.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/workflows")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/users")).StatusCode);

        // 4. Root promotes user to Administrator; Administrator still CANNOT demote or disable Root!
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rootJwt);
        var promoteResp = await client.PutAsJsonAsync($"/api/v1/users/{viewerUserId}/roles", new
        {
            roles = new[] { AutoMauiRoles.Administrator }
        });
        Assert.Equal(HttpStatusCode.OK, promoteResp.StatusCode);

        // Re-login as Administrator to get refreshed claims.
        client.DefaultRequestHeaders.Authorization = null;
        var adminLogin = await (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = userEmail, password = userPass }))
            .Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(adminLogin?.Token);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.Token.AccessToken);
        var demoteRoot = await client.PutAsJsonAsync($"/api/v1/users/{rootUserId}/roles", new { roles = new[] { AutoMauiRoles.Viewer } });
        Assert.Equal(HttpStatusCode.Conflict, demoteRoot.StatusCode);

        var disableRoot = await client.PutAsJsonAsync($"/api/v1/users/{rootUserId}/status", new { isEnabled = false });
        Assert.Equal(HttpStatusCode.Conflict, disableRoot.StatusCode);

        // 5. Scoped API key created by Root with ONLY WorkflowsRead scope.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rootJwt);
        var createKeyResp = await client.PostAsJsonAsync("/api/v1/api-keys", new
        {
            name = "CI Read-Only Key",
            scopes = new[] { AutoMauiPermissions.WorkflowsRead }
        });
        Assert.Equal(HttpStatusCode.Created, createKeyResp.StatusCode);

        var createdKey = await createKeyResp.Content.ReadFromJsonAsync<ApiKeyCreationResult>();
        Assert.NotNull(createdKey);
        Assert.StartsWith("amk_", createdKey.PlaintextKey, StringComparison.Ordinal);

        // Listing keys must never return the plaintext key.
        var listKeysJson = await client.GetStringAsync("/api/v1/api-keys");
        Assert.DoesNotContain(createdKey.PlaintextKey, listKeysJson, StringComparison.Ordinal);

        // Authenticate with X-Api-Key: allowed on GET /api/workflows, forbidden on GET /api/v1/users.
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("X-Api-Key", createdKey.PlaintextKey);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/workflows")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/users")).StatusCode);

        // Revoke key as Root -> X-Api-Key immediately rejected with 401.
        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rootJwt);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/v1/api-keys/{createdKey.Metadata.Id}")).StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("X-Api-Key", createdKey.PlaintextKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/workflows")).StatusCode);
    }

    /// <summary>
    /// Verifies Identity lockout activates after repeated failed login attempts.
    /// </summary>
    [Fact]
    public async Task Login_RepeatedWrongPasswords_TriggersLockout()
    {
        await using var factory = new TestServerFactory("Production", enforceRealAuth: true);
        using var client = factory.CreateClient();

        const string email = "lockout@automaui.local";
        const string password = "Lockout!Password2026#";

        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password });
        var vToken = VerificationTokenRegex().Match(
            factory.EmailSender.SentEmails.Single(e => e.TemplateKind == EmailTemplateKind.EmailVerification).PlainTextBody).Groups[1].Value.Trim();
        await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, token = vToken });

        for (var i = 0; i < 5; i++)
        {
            var bad = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Wrong!Password999#" });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        // 6th attempt even with valid password must be locked out (409 Conflict).
        var locked = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
    }
}
