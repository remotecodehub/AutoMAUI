using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Provisioning;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Comprehensive offline tests verifying centralized encrypted Secret Management, durable key persistence across restarts,
/// idempotent legacy env bootstrap migration, legacy <c>env:</c> compatibility, dynamic secret rotation without restart,
/// Colab multi-profile lifecycle isolation (Provision, GetStatus, RefreshEndpoint, Terminate), RBAC authorization,
/// and zero secret leakage in API responses or database plaintext.
/// </summary>
public sealed partial class SecretManagementTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"Temporary Password:\s*(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex TempPasswordRegex();

    [GeneratedRegex(@"Verification Token:\s*(.+)", RegexOptions.CultureInvariant)]
    private static partial Regex VerificationTokenRegex();

    /// <summary>
    /// Verifies AES-256-GCM encryption at rest (no plaintext in SQLite), durable key persistence across simulated server restarts,
    /// dynamic rotation without restart, legacy env: compatibility, and zero secret exposure in API responses.
    /// </summary>
    [Fact]
    public async Task SecretStore_EncryptsAtRest_SurvivesServerRestart_RotatesDynamically_AndNeverLeaksValues()
    {
        var sharedDbPath = Path.Combine(Path.GetTempPath(), $"automaui-secret-restart-{Guid.NewGuid():N}.db");
        var sharedKeyDir = Path.Combine(Path.GetTempPath(), $"automaui-secret-keys-{Guid.NewGuid():N}");
        const string initialSecret = "SUPER_SECRET_INITIAL_VALUE_987654";
        const string rotatedSecret = "SUPER_SECRET_ROTATED_VALUE_123456";

        try
        {
            var config = new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={sharedDbPath}",
                ["SecretProtection:KeyDirectory"] = sharedKeyDir,
                ["SecretProtection:MasterKey"] = TestServerFactory.DefaultTestJwtKey,
                ["SEED_USER_EMAIL"] = "root-secrets@automaui.local",
                ["LEGACY_TEST_ENV_KEY"] = "LEGACY_ENV_SECRET_VALUE"
            };

            // Instance 1: Create secret via API, verify ciphertext in SQLite, verify zero leakage in API responses.
            await using (var factory1 = new TestServerFactory("Production", config, enforceRealAuth: true))
            {
                using var client1 = factory1.CreateClient();
                await AuthenticateAsRootAsync(client1, factory1, "root-secrets@automaui.local");

                var createResp = await client1.PostAsJsonAsync("/api/v1/secrets", new
                {
                    reference = "secret:runpod.primary",
                    value = initialSecret,
                    provider = ComputeProviderKind.RunPod,
                    category = "ProviderCredential",
                    description = "Primary RunPod key"
                });
                Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
                var createJson = await createResp.Content.ReadAsStringAsync();
                Assert.DoesNotContain(initialSecret, createJson, StringComparison.Ordinal);

                var listJson = await client1.GetStringAsync("/api/v1/secrets");
                Assert.DoesNotContain(initialSecret, listJson, StringComparison.Ordinal);

                // Verify SQLite stores ONLY encrypted envelope, never plaintext.
                await using (var scope = factory1.Services.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<AutoMauiDbContext>();
                    var row = await db.EncryptedSecrets.SingleAsync(s => s.Reference == "secret:runpod.primary");
                    Assert.StartsWith("v1:", row.EncryptedValue, StringComparison.Ordinal);
                    Assert.DoesNotContain(initialSecret, row.EncryptedValue, StringComparison.Ordinal);

                    var resolver = scope.ServiceProvider.GetRequiredService<ISecretReferenceResolver>();
                    Assert.Equal(initialSecret, await resolver.ResolveAsync("secret:runpod.primary"));
                    Assert.Equal("LEGACY_ENV_SECRET_VALUE", await resolver.ResolveAsync("env:LEGACY_TEST_ENV_KEY"));
                }
            }

            // Instance 2 (simulated container restart using same SQLite DB + durable key directory):
            // Secret created in Instance 1 must still decrypt cleanly, and rotation must take effect immediately without restart!
            await using (var factory2 = new TestServerFactory("Production", config, enforceRealAuth: true))
            {
                using var client2 = factory2.CreateClient();

                // Verify secret survived restart and decrypts identically.
                await using (var scope = factory2.Services.CreateAsyncScope())
                {
                    var resolver = scope.ServiceProvider.GetRequiredService<ISecretReferenceResolver>();
                    Assert.Equal(initialSecret, await resolver.ResolveAsync("secret:runpod.primary"));
                }

                // Rotate secret dynamically while Instance 2 is running (no restart).
                var rootUser = factory2.Services.CreateScope().ServiceProvider.GetRequiredService<IAuthService>();
                using (var scope = factory2.Services.CreateAsyncScope())
                {
                    var store = scope.ServiceProvider.GetRequiredService<ISecretStore>();
                    var rotated = await store.UpsertAsync(
                        "root",
                        "secret:runpod.primary",
                        rotatedSecret,
                        ComputeProviderKind.RunPod,
                        "ProviderCredential",
                        "Rotated RunPod key",
                        overwriteExisting: true,
                        ipAddress: null);
                    Assert.True(rotated.IsSuccess);
                    Assert.Equal(2, rotated.Value!.KeyVersion);
                    Assert.NotNull(rotated.Value.LastRotatedAtUtc);

                    var resolver = scope.ServiceProvider.GetRequiredService<ISecretReferenceResolver>();
                    Assert.Equal(rotatedSecret, await resolver.ResolveAsync("secret:runpod.primary"));
                }
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var f in new[] { sharedDbPath, $"{sharedDbPath}-wal", $"{sharedDbPath}-shm" })
            {
                if (File.Exists(f)) { try { File.Delete(f); } catch (IOException) { } }
            }

            if (Directory.Exists(sharedKeyDir))
            {
                try { Directory.Delete(sharedKeyDir, recursive: true); } catch (IOException) { }
            }
        }
    }

    /// <summary>
    /// Verifies idempotent startup migration imports legacy environment secrets into the encrypted store
    /// and never overwrites an existing rotated secret on subsequent startups.
    /// </summary>
    [Fact]
    public async Task BootstrapMigration_ImportsLegacyEnvSecretsIdempotently_AndNeverOverwritesExisting()
    {
        var config = new Dictionary<string, string?>
        {
            ["RUNPOD_API_KEY"] = "LEGACY_RUNPOD_INITIAL_KEY",
            ["AUTOMAI_COLAB_AUTH_B64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"type":"authorized_user","client_id":"legacy"}"""))
        };

        await using var factory = new TestServerFactory("Production", config);
        using var _ = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        var migration = scope.ServiceProvider.GetRequiredService<ISecretBootstrapMigrationService>();

        // Imported on first startup.
        Assert.Equal("LEGACY_RUNPOD_INITIAL_KEY", await store.GetValueAsync("secret:legacy.runpod.apikey"));
        Assert.True(await store.ExistsAsync("secret:legacy.colab.auth"));

        // Rotate the imported secret.
        var rotateResult = await store.UpsertAsync(
            "admin",
            "secret:legacy.runpod.apikey",
            "ROTATED_RUNPOD_KEY_V2",
            ComputeProviderKind.RunPod,
            "ProviderCredential",
            null,
            overwriteExisting: true,
            null);
        Assert.True(rotateResult.IsSuccess);

        // Re-run bootstrap migration -> must NOT overwrite the rotated secret!
        var secondReport = await migration.MigrateLegacyEnvironmentSecretsAsync();
        Assert.Contains("secret:legacy.runpod.apikey", secondReport.SkippedExistingReferences);
        Assert.Equal("ROTATED_RUNPOD_KEY_V2", await store.GetValueAsync("secret:legacy.runpod.apikey"));
    }

    /// <summary>
    /// Verifies that unauthorized callers (anonymous 401 and Viewer 403) cannot access Secret Management API endpoints.
    /// </summary>
    [Fact]
    public async Task SecretsApi_RejectsAnonymousAndNonAdminCallers()
    {
        var config = new Dictionary<string, string?>
        {
            ["SEED_USER_EMAIL"] = "root-rbac-sec@automaui.local"
        };

        await using var factory = new TestServerFactory("Production", config, enforceRealAuth: true);
        using var client = factory.CreateClient();

        // Anonymous -> 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/secrets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/secrets", new { reference = "secret:test.k", value = "v" })).StatusCode);

        // Register & verify a Viewer user -> 403
        const string viewerEmail = "viewer-sec@automaui.local";
        const string viewerPass = "Viewer!Pass2026#";
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email = viewerEmail, password = viewerPass });
        var vToken = VerificationTokenRegex().Match(
            factory.EmailSender.SentEmails.Single(e => e.TemplateKind == EmailTemplateKind.EmailVerification).PlainTextBody).Groups[1].Value.Trim();
        await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = viewerEmail, token = vToken });

        var loginOutcome = await (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = viewerEmail, password = viewerPass }))
            .Content.ReadFromJsonAsync<LoginOutcome>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginOutcome!.Token!.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/secrets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/secrets", new { reference = "secret:test.k", value = "v" })).StatusCode);
    }

    /// <summary>
    /// Verifies that Colab <c>GetStatusAsync</c>, <c>RefreshEndpointAsync</c>, and <c>TerminateAsync</c>
    /// dynamically resolve the bound profile's encrypted secret (not global <c>AuthBase64</c>), isolate credentials
    /// between two Colab profiles, and refuse to fall back to global credentials when a bound profile is disabled.
    /// </summary>
    [Fact]
    public async Task ColabLifecycle_GetStatusRefreshAndTerminate_UseBoundProfileSecretAndNeverFallBackToGlobal()
    {
        var globalAdcJson = """{"type":"authorized_user","client_id":"global-cid","refresh_token":"global-rt","account":"GLOBAL_LEGACY_ACCOUNT"}""";
        var profileAAdcJson = """{"type":"authorized_user","client_id":"a-cid","refresh_token":"a-rt","account":"COLAB_PROFILE_A_ACCOUNT"}""";
        var profileBAdcJson = """{"type":"authorized_user","client_id":"b-cid","refresh_token":"b-rt","account":"COLAB_PROFILE_B_ACCOUNT"}""";

        var config = new Dictionary<string, string?>
        {
            ["AUTOMAI_COLAB_AUTH_B64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(globalAdcJson))
        };

        await using var factory = new TestServerFactory("Production", config);
        using var _ = factory.CreateClient();

        var capturedAdcContents = new List<string>();
        var fakeCli = new CapturingColabCliRunner(capturedAdcContents);

        await using var scope = factory.Services.CreateAsyncScope();
        var secretStore = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        var profileRepo = scope.ServiceProvider.GetRequiredService<IProviderProfileRepository>();
        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var provOptions = factory.Services.GetRequiredService<IOptionsMonitor<ProvisioningOptions>>();

        // Store two isolated Colab secrets in the encrypted store.
        await secretStore.UpsertAsync("root", "secret:colab.account-a", Convert.ToBase64String(Encoding.UTF8.GetBytes(profileAAdcJson)), ComputeProviderKind.GoogleColab, "ProviderCredential", null, true, null);
        await secretStore.UpsertAsync("root", "secret:colab.account-b", Convert.ToBase64String(Encoding.UTF8.GetBytes(profileBAdcJson)), ComputeProviderKind.GoogleColab, "ProviderCredential", null, true, null);

        var profileA = ProviderAccountProfile.Create(ComputeProviderKind.GoogleColab, "Colab A", "a@gmail.com", isEnabled: true, isDefault: false, "{}", "secret:colab.account-a", DateTimeOffset.UtcNow);
        var profileB = ProviderAccountProfile.Create(ComputeProviderKind.GoogleColab, "Colab B", "b@gmail.com", isEnabled: true, isDefault: false, "{}", "secret:colab.account-b", DateTimeOffset.UtcNow);
        await profileRepo.AddAsync(profileA);
        await profileRepo.AddAsync(profileB);

        var colabProvider = new ColabNotebookComputeProvider(
            fakeCli,
            provOptions,
            NullLogger<ColabNotebookComputeProvider>.Instance,
            scopeFactory);

        var opA = ProvisioningOperation.Create(ComputeProviderKind.GoogleColab, "repo", "model.gguf", "main", "T4", 1, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "session-a", DateTimeOffset.UtcNow, providerProfileId: profileA.Id);
        var opB = ProvisioningOperation.Create(ComputeProviderKind.GoogleColab, "repo", "model.gguf", "main", "T4", 1, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "session-b", DateTimeOffset.UtcNow, providerProfileId: profileB.Id);

        // 1. GetStatusAsync for opA uses Profile A's secret (NOT global!).
        var statusA = await colabProvider.GetStatusAsync(opA);
        Assert.True(statusA.IsReachable);
        Assert.Contains("COLAB_PROFILE_A_ACCOUNT", capturedAdcContents.Last(), StringComparison.Ordinal);
        Assert.DoesNotContain("GLOBAL_LEGACY_ACCOUNT", capturedAdcContents.Last(), StringComparison.Ordinal);

        // 2. RefreshEndpointAsync for opB uses Profile B's secret (isolated from A and global!).
        var statusB = await colabProvider.RefreshEndpointAsync(opB);
        Assert.True(statusB.IsReachable);
        Assert.Contains("COLAB_PROFILE_B_ACCOUNT", capturedAdcContents.Last(), StringComparison.Ordinal);

        // 3. TerminateAsync for opA uses Profile A's secret.
        var terminatedA = await colabProvider.TerminateAsync(opA);
        Assert.True(terminatedA);
        Assert.Contains("COLAB_PROFILE_A_ACCOUNT", capturedAdcContents.Last(), StringComparison.Ordinal);

        // 4. Disable Profile B -> GetStatusAsync and TerminateAsync MUST fail and NEVER fall back to global AuthBase64!
        profileB.Update("Colab B", "b@gmail.com", isEnabled: false, "{}", "secret:colab.account-b", DateTimeOffset.UtcNow);
        await profileRepo.UpdateAsync(profileB);

        var countBefore = capturedAdcContents.Count;
        var disabledStatus = await colabProvider.GetStatusAsync(opB);
        Assert.False(disabledStatus.IsReachable);
        Assert.Equal("AuthUnavailable", disabledStatus.NotebookExecutionStatus);
        Assert.False(await colabProvider.TerminateAsync(opB));
        Assert.Equal(countBefore, capturedAdcContents.Count);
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

    /// <summary>
    /// Test CLI runner that reads the temporary ADC file passed via <c>GOOGLE_APPLICATION_CREDENTIALS</c> to assert credential isolation.
    /// </summary>
    private sealed class CapturingColabCliRunner(List<string> capturedAdcContents) : ICliProcessRunner
    {
        public Task<CliProcessResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string>? environmentVariables,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            if (environmentVariables is not null &&
                environmentVariables.TryGetValue("GOOGLE_APPLICATION_CREDENTIALS", out var adcPath) &&
                File.Exists(adcPath))
            {
                capturedAdcContents.Add(File.ReadAllText(adcPath, Encoding.UTF8));
            }

            return Task.FromResult(new CliProcessResult(0, "status: connected", string.Empty, TimedOut: false));
        }
    }
}
