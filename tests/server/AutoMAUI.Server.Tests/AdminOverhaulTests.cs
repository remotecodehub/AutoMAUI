using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Admin;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Automated integration and unit tests covering the Authentication, Instance Lifecycle,
/// and Root-Only Server Administration Overhaul.
/// </summary>
public sealed partial class AdminOverhaulTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"Temporary Password:\s*(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex TempPasswordRegex();

    /// <summary>
    /// Verifies granular credential validation distinguishing Missing, Malformed, and Valid Google Colab ADC payloads.
    /// </summary>
    [Fact]
    public async Task ProviderProfileValidation_DistinguishesMissingMalformedAndValidColabAdc()
    {
        var rootEmail = "root-cred-test@automaui.local";
        await using var factory = new TestServerFactory(
            environmentName: "Development",
            configurationOverrides: new Dictionary<string, string?>
            {
                ["BootstrapAdmin:SeedUserEmail"] = rootEmail,
                ["Jwt:SigningKey"] = "unit-test-signing-key-at-least-32-chars-long-001"
            },
            enforceRealAuth: true);

        using var client = factory.CreateClient();
        await AuthenticateAsRootAsync(client, factory, rootEmail);

        // 1. Create Colab profile referencing a missing secret.
        var createResp = await client.PostAsJsonAsync("/api/v1/provider-profiles", new
        {
            provider = "GoogleColab",
            name = "Colab Missing Secret",
            accountLabel = "missing@gmail.com",
            secretReference = "secret:colab.missing-test",
            isDefault = false,
            isEnabled = true
        });
        createResp.EnsureSuccessStatusCode();
        using var createdDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync());
        var profileId = createdDoc.RootElement.GetProperty("id").GetGuid();

        var missingValResp = await client.PostAsync($"/api/v1/provider-profiles/{profileId:D}/validate", null);
        missingValResp.EnsureSuccessStatusCode();
        var missingVal = await missingValResp.Content.ReadFromJsonAsync<ProviderProfileValidationResult>(JsonOptions);
        Assert.NotNull(missingVal);
        Assert.False(missingVal!.IsValid);
        Assert.Equal(CredentialValidationStatus.Missing, missingVal.CredentialStatus);
        Assert.False(string.IsNullOrWhiteSpace(missingVal.RecommendedAction));

        // 2. Store a malformed non-JSON secret -> Malformed.
        var malformedSecretResp = await client.PostAsJsonAsync("/api/v1/secrets", new
        {
            reference = "secret:colab.missing-test",
            value = "not-valid-json-or-base64",
            provider = "GoogleColab",
            category = "ProviderCredential"
        });
        malformedSecretResp.EnsureSuccessStatusCode();

        var malformedValResp = await client.PostAsync($"/api/v1/provider-profiles/{profileId:D}/validate", null);
        malformedValResp.EnsureSuccessStatusCode();
        var malformedVal = await malformedValResp.Content.ReadFromJsonAsync<ProviderProfileValidationResult>(JsonOptions);
        Assert.NotNull(malformedVal);
        Assert.False(malformedVal!.IsValid);
        Assert.Equal(CredentialValidationStatus.Malformed, malformedVal.CredentialStatus);

        // 3. Rotate to a structurally valid ADC JSON payload (Base64) -> Valid (local structural check).
        var validAdcJson = """{"type":"authorized_user","client_id":"123.apps.googleusercontent.com","client_secret":"sec","refresh_token":"1//test-refresh-token"}""";
        var validB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(validAdcJson));
        var validSecretResp = await client.PutAsJsonAsync("/api/v1/secrets/secret%3Acolab.missing-test", new
        {
            value = validB64,
            provider = "GoogleColab",
            category = "ProviderCredential"
        });
        validSecretResp.EnsureSuccessStatusCode();

        var validValResp = await client.PostAsync($"/api/v1/provider-profiles/{profileId:D}/validate?verifyWithProvider=false", null);
        validValResp.EnsureSuccessStatusCode();
        var validVal = await validValResp.Content.ReadFromJsonAsync<ProviderProfileValidationResult>(JsonOptions);
        Assert.NotNull(validVal);
        Assert.True(validVal!.IsValid);
        Assert.Equal(CredentialValidationStatus.Valid, validVal.CredentialStatus);
        Assert.False(validVal.VerifiedWithProvider);
    }

    /// <summary>
    /// Verifies GPU instance Connect (single active connected endpoint invariant), Disconnect,
    /// Archive (safe local removal), Reconcile, and accurate provider capabilities.
    /// </summary>
    [Fact]
    public async Task InstanceLifecycle_ConnectDisconnectArchiveReconcile_AndCapabilitiesWorkCorrectly()
    {
        var rootEmail = "root-lifecycle-test@automaui.local";
        await using var factory = new TestServerFactory(
            environmentName: "Development",
            configurationOverrides: new Dictionary<string, string?>
            {
                ["BootstrapAdmin:SeedUserEmail"] = rootEmail,
                ["Jwt:SigningKey"] = "unit-test-signing-key-at-least-32-chars-long-002"
            },
            enforceRealAuth: true);

        using var client = factory.CreateClient();
        await AuthenticateAsRootAsync(client, factory, rootEmail);

        // Verify provider capabilities never invent Stop/Suspend/Resume for GoogleColab.
        var providersResp = await client.GetAsync("/api/v1/provision/providers");
        providersResp.EnsureSuccessStatusCode();
        var providers = await providersResp.Content.ReadFromJsonAsync<List<ComputeProviderCapabilityMetadata>>(JsonOptions);
        Assert.NotNull(providers);
        var colabCap = providers!.Single(p => p.Provider == ComputeProviderKind.GoogleColab);
        Assert.False(colabCap.SupportsStopSuspend);
        Assert.False(colabCap.SupportsResume);
        Assert.True(colabCap.SupportsConnect);
        Assert.True(colabCap.SupportsDisconnect);
        Assert.Contains("T4", colabCap.SupportedGpuTypes!);

        // Seed two Ready instances and one Failed instance directly in the repository.
        var now = DateTimeOffset.UtcNow;
        var op1 = ProvisioningOperation.Rehydrate(
            Guid.NewGuid(), ComputeProviderKind.RunPod, "rp-1", "inference", "Qwen/Test", "model-a.gguf", null,
            "RTX 4090", 1, 24, 4096, -1, ProvisioningLifecycleState.Ready, "https://ready-a.example.com",
            TunnelMode.None, null, null, null, now, now, now, null, null, null, false);

        var op2 = ProvisioningOperation.Rehydrate(
            Guid.NewGuid(), ComputeProviderKind.RunPod, "rp-2", "inference", "Qwen/Test", "model-b.gguf", null,
            "RTX 4090", 1, 24, 4096, -1, ProvisioningLifecycleState.Ready, "https://ready-b.example.com",
            TunnelMode.None, null, null, null, now, now, now, null, null, null, false);

        var failedOp = ProvisioningOperation.Rehydrate(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, null, "notebook", "Qwen/Test", "model-c.gguf", null,
            "T4", 1, 16, 4096, -1, ProvisioningLifecycleState.Failed, null,
            TunnelMode.CloudflareQuickTunnel, null, null, null, now, now, null, "COLAB_AUTH_INVALID", "Stored ADC token expired.", null, false);

        using (var scope = factory.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IProvisioningRepository>();
            await repo.AddAsync(op1);
            await repo.AddAsync(op2);
            await repo.AddAsync(failedOp);
        }

        // 1. Connect op1 -> IsConnected=true.
        var connect1 = await client.PostAsync($"/api/v1/provision/instances/{op1.Id:D}/connect", null);
        connect1.EnsureSuccessStatusCode();
        var dto1 = await connect1.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.True(dto1!.IsConnected);

        // 2. Connect op2 -> op2 becomes connected and op1 is automatically disconnected (single active connected endpoint).
        var connect2 = await client.PostAsync($"/api/v1/provision/instances/{op2.Id:D}/connect", null);
        connect2.EnsureSuccessStatusCode();
        var dto2 = await connect2.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.True(dto2!.IsConnected);

        var get1After = await client.GetFromJsonAsync<ProvisionedInstanceResponse>($"/api/v1/provision/instances/{op1.Id:D}", JsonOptions);
        Assert.False(get1After!.IsConnected);

        // 3. Disconnect op2 -> local disconnect without terminating remote instance.
        var disconnect2 = await client.PostAsync($"/api/v1/provision/instances/{op2.Id:D}/disconnect", null);
        disconnect2.EnsureSuccessStatusCode();
        var dto2Disconnected = await disconnect2.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.False(dto2Disconnected!.IsConnected);
        Assert.Equal(ProvisioningLifecycleState.Ready, dto2Disconnected.State);

        // 4. Archive failedOp -> succeeds cleanly and excludes it from default listing.
        var archiveResp = await client.PostAsync($"/api/v1/provision/instances/{failedOp.Id:D}/archive", null);
        archiveResp.EnsureSuccessStatusCode();
        var archiveResult = await archiveResp.Content.ReadFromJsonAsync<ArchiveInstanceResult>(JsonOptions);
        Assert.True(archiveResult!.Archived);

        var visibleList = await client.GetFromJsonAsync<List<ProvisionedInstanceResponse>>("/api/v1/provision/instances", JsonOptions);
        Assert.DoesNotContain(visibleList!, i => i.Id == failedOp.Id);

        var allList = await client.GetFromJsonAsync<List<ProvisionedInstanceResponse>>("/api/v1/provision/instances?includeArchived=true", JsonOptions);
        Assert.Contains(allList!, i => i.Id == failedOp.Id && i.IsArchived);

        // 5. Reconcile endpoint returns structured report.
        var reconcileResp = await client.PostAsync("/api/v1/provision/reconcile", null);
        reconcileResp.EnsureSuccessStatusCode();
        var reconcileReport = await reconcileResp.Content.ReadFromJsonAsync<ReconcileInstancesReport>(JsonOptions);
        Assert.NotNull(reconcileReport);
    }

    /// <summary>
    /// Verifies Root-only administrative reset (dry-run vs execution, key preservation),
    /// allowlisted runtime configuration (validation, secret masking, audit),
    /// safe restart supervisor prerequisites, and selectable API key permissions.
    /// </summary>
    [Fact]
    public async Task RootAdminEndpoints_EnforceAuthorization_DryRunReset_AllowlistedConfig_AndSupervisorPrerequisites()
    {
        var rootEmail = "root-admin-test@automaui.local";
        await using var factory = new TestServerFactory(
            environmentName: "Development",
            configurationOverrides: new Dictionary<string, string?>
            {
                ["BootstrapAdmin:SeedUserEmail"] = rootEmail,
                ["Jwt:SigningKey"] = "unit-test-signing-key-at-least-32-chars-long-003"
            },
            enforceRealAuth: true);

        using var anonClient = factory.CreateClient();
        var unauthReset = await anonClient.PostAsJsonAsync("/api/v1/admin/reset", new AdminResetRequest([AdminResetScope.ProvisionedInstances], DryRun: true));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthReset.StatusCode);

        using var rootClient = factory.CreateClient();
        await AuthenticateAsRootAsync(rootClient, factory, rootEmail);

        // 1. Selectable API key permissions endpoint returns authoritative permissions list.
        var permsResp = await rootClient.GetAsync("/api/v1/api-keys/permissions");
        permsResp.EnsureSuccessStatusCode();
        var permsJson = await permsResp.Content.ReadAsStringAsync();
        Assert.Contains(AutoMauiPermissions.ProvisioningInstancesRead, permsJson, StringComparison.Ordinal);

        // 2. Runtime config GET returns allowlisted entries and rejects non-allowlisted keys on preview.
        var configList = await rootClient.GetFromJsonAsync<List<RuntimeConfigEntryDescriptor>>("/api/v1/admin/config", JsonOptions);
        Assert.NotNull(configList);
        Assert.Contains(configList!, c => c.Key == "Inference:Endpoint");
        Assert.Contains(configList!, c => c.Key == "Smtp:Password" && c.IsSecret);

        var invalidPreviewResp = await rootClient.PostAsJsonAsync("/api/v1/admin/config/preview", new
        {
            updates = new[] { new RuntimeConfigUpdateItem("Database:ConnectionString", "Data Source=evil.db") }
        });
        invalidPreviewResp.EnsureSuccessStatusCode();
        var invalidPreview = await invalidPreviewResp.Content.ReadFromJsonAsync<RuntimeConfigPreviewResult>(JsonOptions);
        Assert.False(invalidPreview!.IsValid);

        // 3. Apply valid non-secret + secret update -> secret is masked on subsequent GET and never logged in audit.
        const string secretValue = "SUPER_SECRET_SMTP_PASS_999";
        var applyResp = await rootClient.PutAsJsonAsync("/api/v1/admin/config", new
        {
            updates = new[]
            {
                new RuntimeConfigUpdateItem("Inference:ModelId", "qwen2.5-1.5b-instruct"),
                new RuntimeConfigUpdateItem("Smtp:Password", secretValue)
            },
            confirmApply = true
        });
        applyResp.EnsureSuccessStatusCode();

        var afterConfig = await rootClient.GetFromJsonAsync<List<RuntimeConfigEntryDescriptor>>("/api/v1/admin/config", JsonOptions);
        var smtpPassEntry = afterConfig!.Single(c => c.Key == "Smtp:Password");
        Assert.True(smtpPassEntry.IsConfigured);
        Assert.Equal("********", smtpPassEntry.CurrentValue);
        Assert.DoesNotContain(secretValue, JsonSerializer.Serialize(afterConfig), StringComparison.Ordinal);

        // 4. Dry-run reset preview does not mutate; execution with confirmDestructive=true succeeds and preserves encryption keys.
        var previewResetResp = await rootClient.PostAsJsonAsync("/api/v1/admin/reset",
            new AdminResetRequest([AdminResetScope.RuntimeConfiguration], DryRun: true, ConfirmDestructive: false));
        previewResetResp.EnsureSuccessStatusCode();
        var previewReset = await previewResetResp.Content.ReadFromJsonAsync<AdminResetReport>(JsonOptions);
        Assert.True(previewReset!.DryRun);
        Assert.True(previewReset.EncryptionKeysPreserved);
        Assert.True(previewReset.DatabaseFilePreserved);
        Assert.Equal(1, previewReset.TotalAffectedCount);

        var execResetResp = await rootClient.PostAsJsonAsync("/api/v1/admin/reset",
            new AdminResetRequest([AdminResetScope.RuntimeConfiguration], DryRun: false, ConfirmDestructive: true));
        execResetResp.EnsureSuccessStatusCode();
        var execReset = await execResetResp.Content.ReadFromJsonAsync<AdminResetReport>(JsonOptions);
        Assert.False(execReset!.DryRun);
        Assert.True(execReset.EncryptionKeysPreserved);
        Assert.True(execReset.DatabaseFilePreserved);

        // 5. Restart status reports SupervisorConfigured=false when AUTOMAI_SUPERVISOR_URL is unset, and POST /restart returns 400.
        var restartStatus = await rootClient.GetFromJsonAsync<ServerRestartStatus>("/api/v1/admin/restart/status", JsonOptions);
        Assert.False(restartStatus!.SupervisorConfigured);

        var restartResp = await rootClient.PostAsJsonAsync("/api/v1/admin/restart", new { confirmRestart = true, reason = "Test" });
        Assert.Equal(HttpStatusCode.BadRequest, restartResp.StatusCode);

        // 6. Audit endpoint records reset and config update without leaking secrets.
        var auditEntries = await rootClient.GetFromJsonAsync<List<SecurityAuditEntry>>("/api/v1/admin/audit?limit=20", JsonOptions);
        Assert.NotNull(auditEntries);
        Assert.Contains(auditEntries!, a => a.EventType == "admin.config.updated");
        Assert.Contains(auditEntries!, a => a.EventType == "admin.reset.executed");
        Assert.DoesNotContain(secretValue, JsonSerializer.Serialize(auditEntries), StringComparison.Ordinal);
    }

    private static async Task AuthenticateAsRootAsync(HttpClient client, TestServerFactory factory, string rootEmail)
    {
        var bootstrapEmail = factory.EmailSender.SentEmails.Single(
            e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);
        var tempPassword = TempPasswordRegex().Match(bootstrapEmail.PlainTextBody).Groups[1].Value;

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = rootEmail, password = tempPassword });
        loginResp.EnsureSuccessStatusCode();
        var outcome = await loginResp.Content.ReadFromJsonAsync<LoginOutcome>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outcome!.Token!.AccessToken);
    }
}
