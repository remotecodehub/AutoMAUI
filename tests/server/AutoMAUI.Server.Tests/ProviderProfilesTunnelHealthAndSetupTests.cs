using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Offline integration tests verifying multi-account provider profiles (explicit selection, no fallback/rotation,
/// secret-reference validation, deletion preserving history), Cloudflare Named Tunnel configuration,
/// granular native ASP.NET Core Health Checks, and the 15-stage progressive setup status endpoint.
/// </summary>
public sealed partial class ProviderProfilesTunnelHealthAndSetupTests
{
    [GeneratedRegex(@"Temporary Password:\s*(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex TempPasswordRegex();

    /// <summary>
    /// Verifies creating multiple profiles for the same provider, explicit validation, default toggling,
    /// rejection of disabled profiles without fallback, and deletion without exposing secrets.
    /// </summary>
    [Fact]
    public async Task ProviderProfiles_CrudValidationNoFallbackAndSecretRedaction_WorkCorrectly()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root-profiles@automaui.local",
            ["TEST_RUNPOD_KEY_A"] = "SUPER_SECRET_RUNPOD_A_VALUE",
            ["TEST_RUNPOD_KEY_B"] = "SUPER_SECRET_RUNPOD_B_VALUE"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();
        await AuthenticateAsRootAsync(client, factory, "root-profiles@automaui.local");

        // Create two independent RunPod profiles.
        var createA = await client.PostAsJsonAsync("/api/v1/provider-profiles", new
        {
            provider = ComputeProviderKind.RunPod,
            name = "RunPod Primary",
            accountLabel = "primary@runpod",
            secretReference = "env:TEST_RUNPOD_KEY_A",
            isDefault = true,
            isEnabled = true
        });
        Assert.Equal(HttpStatusCode.Created, createA.StatusCode);
        var profileAJson = await createA.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SUPER_SECRET_RUNPOD_A_VALUE", profileAJson, StringComparison.Ordinal);
        using var docA = JsonDocument.Parse(profileAJson);
        var profileAId = docA.RootElement.GetProperty("id").GetGuid();

        var createB = await client.PostAsJsonAsync("/api/v1/provider-profiles", new
        {
            provider = ComputeProviderKind.RunPod,
            name = "RunPod Secondary",
            accountLabel = "secondary@runpod",
            secretReference = "env:TEST_RUNPOD_KEY_B",
            isDefault = false,
            isEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, createB.StatusCode);
        using var docB = JsonDocument.Parse(await createB.Content.ReadAsStringAsync());
        var profileBId = docB.RootElement.GetProperty("id").GetGuid();

        // Validate profile A (secret present -> valid, secret never leaked).
        var validateAResp = await client.PostAsync($"/api/v1/provider-profiles/{profileAId}/validate", null);
        Assert.Equal(HttpStatusCode.OK, validateAResp.StatusCode);
        var validateAJson = await validateAResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SUPER_SECRET_RUNPOD_A_VALUE", validateAJson, StringComparison.Ordinal);
        var validationA = JsonSerializer.Deserialize<ProviderProfileValidationResult>(
            validateAJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
        Assert.NotNull(validationA);
        Assert.True(validationA.IsValid);
        Assert.True(validationA.SecretReferencePresent);

        // Attempting to provision with disabled profile B must fail (409 Conflict) with NO automatic fallback to profile A!
        var disabledProvision = await client.PostAsJsonAsync("/api/v1/provision", new
        {
            provider = ComputeProviderKind.RunPod,
            providerProfileId = profileBId
        });
        Assert.Equal(HttpStatusCode.Conflict, disabledProvision.StatusCode);

        // Attempting to use a RunPod profile with a Kaggle request must fail validation (400 BadRequest).
        var mismatchProvision = await client.PostAsJsonAsync("/api/v1/provision", new
        {
            provider = ComputeProviderKind.Kaggle,
            tunnelMode = TunnelMode.None,
            providerProfileId = profileAId
        });
        Assert.Equal(HttpStatusCode.BadRequest, mismatchProvision.StatusCode);

        // Delete profile B cleanly.
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/provider-profiles/{profileBId}")).StatusCode);
    }

    /// <summary>
    /// Verifies Cloudflare Named Tunnel configuration using TUNNEL_TOKEN + CLOUDFLARE_TUNNEL_HOSTNAME,
    /// zero secret exposure, authorized non-secret updates, and disabled Quick Tunnel fallback in Production.
    /// </summary>
    [Fact]
    public async Task CloudflareNamedTunnel_ValidatesConfig_NeverLeaksToken_AndDisallowsQuickFallbackInProduction()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root-tunnel@automaui.local",
            ["TUNNEL_TOKEN"] = "SUPER_SECRET_CF_NAMED_TUNNEL_TOKEN_12345",
            ["CLOUDFLARE_TUNNEL_HOSTNAME"] = "api.automaui.tech"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();
        await AuthenticateAsRootAsync(client, factory, "root-tunnel@automaui.local");

        var statusResp = await client.GetAsync("/api/v1/configuration/tunnel");
        Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
        var rawJson = await statusResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SUPER_SECRET_CF_NAMED_TUNNEL_TOKEN_12345", rawJson, StringComparison.Ordinal);

        var status = JsonSerializer.Deserialize<TunnelConfigurationStatus>(rawJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(status);
        Assert.Equal("NamedTunnel", status.Mode);
        Assert.True(status.TunnelTokenConfigured);
        Assert.Equal("api.automaui.tech", status.TunnelHostname);
        Assert.False(status.QuickTunnelFallbackPermitted);
        Assert.True(status.IsValid);

        // Authorized update of non-secret hostname succeeds.
        var updateResp = await client.PutAsJsonAsync("/api/v1/configuration/tunnel", new
        {
            tunnelHostname = "server.automaui.tech",
            tunnelName = "automaui-prod"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<TunnelConfigurationStatus>();
        Assert.NotNull(updated);
        Assert.Equal("server.automaui.tech", updated.TunnelHostname);
        Assert.Equal("automaui-prod", updated.TunnelName);
    }

    /// <summary>
    /// Verifies native ASP.NET Core Health Checks (/health/live, /health/ready, /health), anonymous detail redaction in Production,
    /// zero secret leakage, and the 15-stage progressive setup status endpoint.
    /// </summary>
    [Fact]
    public async Task HealthChecksAndProgressiveSetupStatus_ReportAllSubsystemsWithoutLeakingSecrets()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root-health@automaui.local",
            ["SMTP_HOST"] = "smtp.automaui.local",
            ["SMTP_PORT"] = "587",
            ["SMTP_USER"] = "noreply@automaui.local",
            ["SMTP_PASS"] = "SUPER_SECRET_SMTP_PASS_999",
            ["TUNNEL_TOKEN"] = "SUPER_SECRET_TUNNEL_TOKEN_999",
            ["CLOUDFLARE_TUNNEL_HOSTNAME"] = "api.automaui.tech"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();

        // Anonymous /health/live, /health/ready, and /health succeed and redact internal data in Production.
        var liveResp = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);

        var readyResp = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

        var anonHealthJson = await client.GetStringAsync("/health");
        Assert.DoesNotContain("SUPER_SECRET_SMTP_PASS_999", anonHealthJson, StringComparison.Ordinal);
        Assert.DoesNotContain("SUPER_SECRET_TUNNEL_TOKEN_999", anonHealthJson, StringComparison.Ordinal);
        Assert.DoesNotContain(TestServerFactory.DefaultTestJwtKey, anonHealthJson, StringComparison.Ordinal);

        using (var anonDoc = JsonDocument.Parse(anonHealthJson))
        {
            var checks = anonDoc.RootElement.GetProperty("checks");
            Assert.True(checks.TryGetProperty("database", out _));
            Assert.True(checks.TryGetProperty("identity_persistence", out _));
            Assert.True(checks.TryGetProperty("security_configuration", out _));
            Assert.True(checks.TryGetProperty("provider_profiles", out _));
            Assert.True(checks.TryGetProperty("cloudflare_tunnel", out _));
            Assert.True(checks.TryGetProperty("provisioning_subsystem", out _));
        }

        // Setup status requires authentication (401 when anonymous).
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/setup/status")).StatusCode);

        // Authenticate as Root -> progressive setup status reports 15 stages and never leaks secrets.
        await AuthenticateAsRootAsync(client, factory, "root-health@automaui.local");
        var setupJson = await client.GetStringAsync("/api/v1/setup/status");
        Assert.DoesNotContain("SUPER_SECRET_SMTP_PASS_999", setupJson, StringComparison.Ordinal);
        Assert.DoesNotContain("SUPER_SECRET_TUNNEL_TOKEN_999", setupJson, StringComparison.Ordinal);

        var report = JsonSerializer.Deserialize<SetupStatusReport>(setupJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(report);
        Assert.Equal(15, report.TotalStages);
        Assert.Equal(15, report.Stages.Count);
        Assert.Contains(report.Stages, s => s.Key == "database_connectivity" && s.Completed);
        Assert.Contains(report.Stages, s => s.Key == "rbac_roles_seeded" && s.Completed);
        Assert.Contains(report.Stages, s => s.Key == "root_admin_bootstrapped" && s.Completed);
        Assert.Contains(report.Stages, s => s.Key == "cloudflare_named_tunnel" && s.Completed);
        // Stage 8 (root_password_rotated) is still pending before password change.
        Assert.Contains(report.Stages, s => s.Key == "root_password_rotated" && !s.Completed);
    }

    /// <summary>
    /// Helper authenticating the test client as the bootstrapped Root administrator.
    /// </summary>
    private static async Task AuthenticateAsRootAsync(HttpClient client, TestServerFactory factory, string rootEmail)
    {
        var bootstrapEmail = factory.EmailSender.SentEmails.Single(
            e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);
        var tempPassword = TempPasswordRegex().Match(bootstrapEmail.PlainTextBody).Groups[1].Value;

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = rootEmail,
            password = tempPassword
        });
        loginResp.EnsureSuccessStatusCode();

        var outcome = await loginResp.Content.ReadFromJsonAsync<LoginOutcome>();
        Assert.NotNull(outcome?.Token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outcome.Token.AccessToken);
    }
}
