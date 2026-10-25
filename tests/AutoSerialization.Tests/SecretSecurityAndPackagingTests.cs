using System.IO.Compression;
using AutoCore;
using AutoPackages.Abstractions.Context;
using AutoSerialization.Context;
using AutoSerialization.Secrets;
using AutoSerialization.Secrets.Providers.HashicorpVault;
using NSubstitute;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Security regression tests for Issue #5 covering:
/// 1. Automatic secret masking at execution-context and secret-store logging boundaries.
/// 2. Prevention of secret leakage through exception messages, diagnostics, and formatted output.
/// 3. ZIP/archive-level security tests verifying that secret declarations are preserved while secret values are rejected and never persisted.
/// </summary>
public class SecretSecurityAndPackagingTests
{
    private const string SyntheticSecretAlpha = "synthetic-secret-alpha-987654";
    private const string SyntheticSecretBeta = "synthetic-secret-beta-123456";
    private const string SyntheticLeakInException = "synthetic-leak-in-exception-778899";
    private const string SyntheticTokenInUrl = "synthetic-vault-token-in-url-554433";

    // =========================================================================
    // 1. Automatic masking at logging boundaries
    // =========================================================================

    [Fact]
    public async Task ExecutionContext_AutomaticallyMasksResolvedSecrets_InSubsequentLogMessages()
    {
        var recordingLogger = new TestRecordingLogger();
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("vault");

        var reference = SecretReference.Parse("ErpApiKey", "vault/erp/api-key");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, SyntheticSecretAlpha));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ErpApiKey", Reference = "vault/erp/api-key", Required = true }
        };

        var secretStore = new AutomationSecretStore(declarations, registry);
        var variableStore = new AutomationVariableStore();

        using var tempDir = new TempDirectoryFixture();
        var context = new AutomationExecutionContext(
            tempDir.Path,
            variableStore,
            secretStore,
            logger: recordingLogger);

        // Before resolution: non-sensitive log message passes through unchanged
        context.Logger.LogInfo("Service starting initialization...");
        Assert.Contains(recordingLogger.InfoMessages, m => m == "Service starting initialization...");

        // Resolve the secret through the context
        var resolved = await context.Secrets.ResolveSecretAsync("ErpApiKey");
        Assert.Equal(SyntheticSecretAlpha, resolved);

        // Subsequent logging containing the secret must be automatically masked across all log levels
        context.Logger.LogDebug($"Debug message: using credential {SyntheticSecretAlpha} for auth");
        context.Logger.LogInfo($"Info message: session established with token {SyntheticSecretAlpha}");
        context.Logger.LogWarning($"Warning message: key {SyntheticSecretAlpha} is near expiration");
        context.Logger.LogError($"Error message: call failed with token {SyntheticSecretAlpha}", new Exception("Test failure"));

        // Assert that the synthetic secret never appears in plaintext in any logged message
        foreach (var message in recordingLogger.AllMessages)
        {
            Assert.DoesNotContain(SyntheticSecretAlpha, message);
        }

        // Verify that the replacement marker '***' was applied
        Assert.Contains(recordingLogger.DebugMessages, m => m.Contains("***"));
        Assert.Contains(recordingLogger.InfoMessages, m => m.Contains("***"));
        Assert.Contains(recordingLogger.WarningMessages, m => m.Contains("***"));
        Assert.Contains(recordingLogger.ErrorMessages, m => m.Contains("***"));
    }

    [Fact]
    public async Task ExecutionContext_MasksMultipleSecrets_ResolvedAtDifferentTimes()
    {
        var recordingLogger = new TestRecordingLogger();
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("vault");

        var refAlpha = SecretReference.Parse("SecretA", "vault/a");
        var refBeta = SecretReference.Parse("SecretB", "vault/b");

        provider.ResolveSecretAsync(Arg.Is<SecretResolutionRequest>(r => r.Reference.LogicalName == "SecretA"), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(refAlpha, SyntheticSecretAlpha));
        provider.ResolveSecretAsync(Arg.Is<SecretResolutionRequest>(r => r.Reference.LogicalName == "SecretB"), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(refBeta, SyntheticSecretBeta));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "SecretA", Reference = "vault/a" },
            new() { Name = "SecretB", Reference = "vault/b" }
        };

        var secretStore = new AutomationSecretStore(declarations, registry);
        using var tempDir = new TempDirectoryFixture();
        var context = new AutomationExecutionContext(tempDir.Path, new AutomationVariableStore(), secretStore, logger: recordingLogger);

        await context.Secrets.ResolveSecretAsync("SecretA");
        await context.Secrets.ResolveSecretAsync("SecretB");

        context.Logger.LogInfo($"Connecting to A with {SyntheticSecretAlpha} and B with {SyntheticSecretBeta}.");

        string lastMsg = recordingLogger.InfoMessages.Last();
        Assert.DoesNotContain(SyntheticSecretAlpha, lastMsg);
        Assert.DoesNotContain(SyntheticSecretBeta, lastMsg);
        Assert.Equal("Connecting to A with *** and B with ***.", lastMsg);
    }

    [Fact]
    public async Task SecretStore_AutomaticallyMasksSecrets_InStoreInternalLogging()
    {
        var recordingLogger = new TestRecordingLogger();
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("vault");

        var reference = SecretReference.Parse("ApiKey", "vault/keys/api");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, SyntheticSecretAlpha));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "vault/keys/api" }
        };

        // Note: the caller supplies the raw recordingLogger without manually wrapping it
        var store = new AutomationSecretStore(declarations, registry, logger: recordingLogger);

        await store.ResolveSecretAsync("ApiKey");

        // The store's internal logger must be automatically protected
        foreach (var msg in recordingLogger.AllMessages)
        {
            Assert.DoesNotContain(SyntheticSecretAlpha, msg);
        }
    }

    [Fact]
    public void MaskingServiceLogger_RedactsExceptions_ContainingRegisteredSecrets()
    {
        var recordingLogger = new TestRecordingLogger();
        var masker = new SecretMasker();
        masker.RegisterSecret(SyntheticLeakInException);

        var logger = new MaskingServiceLogger(recordingLogger, masker);

        var innerEx = new InvalidOperationException($"Inner failure with token {SyntheticLeakInException}");
        var topEx = new HttpRequestException($"HTTP request failed: {SyntheticLeakInException}", innerEx);

        logger.LogError("An error occurred during communication", topEx);

        Assert.Single(recordingLogger.LoggedExceptions);
        var loggedEx = recordingLogger.LoggedExceptions[0];

        // The logged exception must be a SecretRedactedException
        var redactedEx = Assert.IsType<SecretRedactedException>(loggedEx);
        Assert.Equal(typeof(HttpRequestException).FullName, redactedEx.OriginalExceptionType);

        // Plaintext secret must never appear in the exception message or ToString
        Assert.DoesNotContain(SyntheticLeakInException, redactedEx.Message);
        Assert.DoesNotContain(SyntheticLeakInException, redactedEx.ToString());
        Assert.Contains("***", redactedEx.Message);
    }

    [Fact]
    public void MaskingServiceLogger_LeavesSafeExceptions_Untouched()
    {
        var recordingLogger = new TestRecordingLogger();
        var masker = new SecretMasker();
        masker.RegisterSecret(SyntheticSecretAlpha);

        var logger = new MaskingServiceLogger(recordingLogger, masker);
        var safeEx = new ArgumentNullException("paramName", "Safe parameter validation error");

        logger.LogError("Safe failure", safeEx);

        Assert.Single(recordingLogger.LoggedExceptions);
        Assert.Same(safeEx, recordingLogger.LoggedExceptions[0]);
    }

    [Fact]
    public void MaskingServiceLogger_Wrap_IsIdempotent()
    {
        var innerLogger = Substitute.For<IServiceLogger>();
        var masker = new SecretMasker();

        var wrapped1 = MaskingServiceLogger.Wrap(innerLogger, masker);
        var wrapped2 = MaskingServiceLogger.Wrap(wrapped1, masker);

        Assert.Same(wrapped1, wrapped2);
    }

    [Fact]
    public void AutomationExecutionContext_MismatchedMasker_ThrowsArgumentException()
    {
        var registry = new SecretProviderRegistry();
        var store = new AutomationSecretStore(null, registry);
        var differentMasker = new SecretMasker();

        using var tempDir = new TempDirectoryFixture();
        Assert.Throws<ArgumentException>(() => new AutomationExecutionContext(
            tempDir.Path,
            new AutomationVariableStore(),
            store,
            secretMasker: differentMasker));
    }

    // =========================================================================
    // 2. Prevent secret leakage through exception messages and diagnostics
    // =========================================================================

    [Fact]
    public async Task SecretStore_ProviderThrowsException_WithSecretValue_NeverLeaksInDiagnosticsOrLogs()
    {
        var recordingLogger = new TestRecordingLogger();
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("untrusted-provider");

        // Provider throws an exception containing a sensitive secret value in its message
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns<SecretResolutionResult>(_ => throw new InvalidOperationException(
                $"Connection to Vault failed while authenticating with token {SyntheticLeakInException}: access denied"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "PaymentKey", Reference = "untrusted/pay/key", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry, logger: recordingLogger);

        var resolved = await store.ResolveSecretAsync("PaymentKey");

        Assert.Null(resolved);
        Assert.NotEmpty(store.Diagnostics);

        // Verify expected diagnostic codes are preserved
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.SecretResolutionFailed);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);

        // Verify the synthetic secret NEVER appears in any diagnostic message or ToString
        foreach (var diag in store.Diagnostics)
        {
            Assert.DoesNotContain(SyntheticLeakInException, diag.Message);
            Assert.DoesNotContain(SyntheticLeakInException, diag.ToString());

            // Diagnostic must still provide useful non-sensitive context (provider name and failure category)
            if (diag.Code == SecretDiagnosticCodes.SecretResolutionFailed)
            {
                Assert.Contains("untrusted-provider", diag.Message);
                Assert.Contains("InvalidOperationException", diag.Message);
            }
        }

        // Verify the synthetic secret NEVER appears in any log message
        foreach (var msg in recordingLogger.AllMessages)
        {
            Assert.DoesNotContain(SyntheticLeakInException, msg);
        }
    }

    [Fact]
    public async Task SecretStore_ProviderReturnsDiagnostic_ContainingRegisteredSecret_IsMasked()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("ApiKey", "fake-vault/api/key");
        var badDiag = new PackageDiagnostic(
            SecretDiagnosticCodes.SecretResolutionFailed,
            $"Resolution error exposing secret: {SyntheticSecretAlpha}",
            DiagnosticSeverity.Error,
            "ApiKey");

        var resultWithDiag = SecretResolutionResult.ProviderError(reference, "fake-vault", $"Resolution error exposing secret: {SyntheticSecretAlpha}");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(resultWithDiag);

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var masker = new SecretMasker();
        masker.RegisterSecret(SyntheticSecretAlpha);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "fake-vault/api/key", Required = false }
        };

        var store = new AutomationSecretStore(declarations, registry, masker: masker);

        await store.ResolveSecretAsync("ApiKey");

        foreach (var diag in store.Diagnostics)
        {
            Assert.DoesNotContain(SyntheticSecretAlpha, diag.Message);
            Assert.Contains("***", diag.Message);
        }
    }

    [Fact]
    public async Task SecretStore_ProviderThrowsCancellation_WithSecretMessage_DoesNotLeakRawException()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("cancelling-vault");

        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns<SecretResolutionResult>(_ => throw new OperationCanceledException(
                $"Cancelled while resolving token {SyntheticLeakInException}"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "Key", Reference = "cancelling-vault/key" }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() => store.ResolveSecretAsync("Key"));
        Assert.DoesNotContain(SyntheticLeakInException, ex.Message);
    }

    [Fact]
    public void HashicorpVaultConfiguration_GetRedactedServerUrl_RemovesUserInfoAndQueryCredentials()
    {
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri($"https://user:{SyntheticTokenInUrl}@vault.corp.net:8200/v1/secret?token={SyntheticTokenInUrl}#key={SyntheticTokenInUrl}"),
            Token = SyntheticTokenInUrl
        };

        string redactedUrl = config.GetRedactedServerUrl();
        string configStr = config.ToString();

        Assert.DoesNotContain(SyntheticTokenInUrl, redactedUrl);
        Assert.DoesNotContain(SyntheticTokenInUrl, configStr);

        Assert.Equal("https://vault.corp.net:8200/v1/secret", redactedUrl);
        Assert.Contains("[REDACTED]", configStr);
    }

    // =========================================================================
    // 3. ZIP/archive-level security tests
    // =========================================================================

    [Fact]
    public async Task PackageBuilder_ValidManifestWithSecretReferences_BuildsValidZipWithoutSecretValues()
    {
        using var tempFixture = new TempDirectoryFixture();
        string workspaceDir = tempFixture.Path;

        // Valid manifest declaring secret references without values
        string indexJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.SecureAutomation",
          "version": "1.0.0",
          "name": "Secure Automation",
          "secrets": [
            {
              "name": "ErpApiKey",
              "reference": "vault/erp/api-key",
              "required": true,
              "description": "API Key reference for ERP"
            },
            {
              "name": "DbPassword",
              "reference": "vault://credentials/db#password",
              "required": false
            }
          ]
        }
        """;

        await File.WriteAllTextAsync(Path.Combine(workspaceDir, "index.json"), indexJson);

        string zipPath = Path.Combine(Path.GetTempPath(), $"AutoMAUI_ValidSec_{Guid.NewGuid():N}.zip");

        try
        {
            var builder = new AutomationPackageBuilder();
            await builder.BuildFromDirectoryAsync(workspaceDir, zipPath);

            Assert.True(File.Exists(zipPath));

            // Inspect the generated ZIP archive entries and contents
            using var zip = ZipFile.OpenRead(zipPath);
            Assert.NotEmpty(zip.Entries);

            var indexEntry = zip.GetEntry("index.json");
            Assert.NotNull(indexEntry);

            using var reader = new StreamReader(indexEntry.Open());
            string readIndex = await reader.ReadToEndAsync();

            // Secret references must be preserved
            Assert.Contains("ErpApiKey", readIndex);
            Assert.Contains("vault/erp/api-key", readIndex);
            Assert.Contains("DbPassword", readIndex);
            Assert.Contains("vault://credentials/db#password", readIndex);

            // Verify no secret value fields exist
            Assert.DoesNotContain("\"value\"", readIndex);
            Assert.DoesNotContain("\"secretValue\"", readIndex);
            Assert.DoesNotContain("\"password\"", readIndex);
            Assert.DoesNotContain("\"token\"", readIndex);
            Assert.DoesNotContain(SyntheticSecretAlpha, readIndex);

            // Verify the archive passes standard package validation
            var packageService = new AutomationPackageService();
            var valResult = await packageService.ValidateArchiveAsync(zipPath);
            Assert.True(valResult.IsValid);
        }
        finally
        {
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }
        }
    }

    [Fact]
    public async Task PackageBuilder_ManifestContainingSecretValue_IsRejected_AndNoZipIsProduced()
    {
        using var tempFixture = new TempDirectoryFixture();
        string workspaceDir = tempFixture.Path;

        // Illegal manifest attempting to store secret value directly
        string invalidIndexJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "Acme.InsecureAutomation",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "ErpApiKey",
              "value": "{{SyntheticSecretAlpha}}"
            }
          ]
        }
        """;

        await File.WriteAllTextAsync(Path.Combine(workspaceDir, "index.json"), invalidIndexJson);

        string zipPath = Path.Combine(Path.GetTempPath(), $"AutoMAUI_InvalidSec_{Guid.NewGuid():N}.zip");

        try
        {
            var builder = new AutomationPackageBuilder();

            // Must throw PackageValidationException before creating an invalid ZIP
            var ex = await Assert.ThrowsAsync<PackageValidationException>(
                () => builder.BuildFromDirectoryAsync(workspaceDir, zipPath));

            // Verify the diagnostic is PKG082 (SecretValueNotAllowed)
            Assert.Contains(ex.ValidationResult.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);

            // Verify the destination ZIP was not created or completed
            Assert.False(File.Exists(zipPath));
        }
        finally
        {
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }
        }
    }

    [Fact]
    public async Task PackageBuilder_ManifestWithRootLevelSecretField_IsRejectedWithPKG082()
    {
        using var tempFixture = new TempDirectoryFixture();
        string workspaceDir = tempFixture.Path;

        string invalidIndexJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "Acme.InsecureRoot",
          "version": "1.0.0",
          "password": "{{SyntheticSecretAlpha}}"
        }
        """;

        await File.WriteAllTextAsync(Path.Combine(workspaceDir, "index.json"), invalidIndexJson);

        string zipPath = Path.Combine(Path.GetTempPath(), $"AutoMAUI_RootSec_{Guid.NewGuid():N}.zip");

        try
        {
            var builder = new AutomationPackageBuilder();
            var ex = await Assert.ThrowsAsync<PackageValidationException>(
                () => builder.BuildFromDirectoryAsync(workspaceDir, zipPath));

            Assert.Contains(ex.ValidationResult.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
            Assert.False(File.Exists(zipPath));
        }
        finally
        {
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }
        }
    }

    [Fact]
    public async Task PackageService_ValidateWorkspace_DetectsIllegalSecrets_BeforePackaging()
    {
        using var tempFixture = new TempDirectoryFixture();
        string workspaceDir = tempFixture.Path;

        string invalidIndexJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "Acme.TestService",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "Token",
              "token": "{{SyntheticSecretAlpha}}"
            }
          ]
        }
        """;

        await File.WriteAllTextAsync(Path.Combine(workspaceDir, "index.json"), invalidIndexJson);

        var service = new AutomationPackageService();
        var result = await service.ValidateWorkspaceAsync(workspaceDir);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
    }
}

/// <summary>
/// In-memory test recording logger for verifying masking behavior across log levels.
/// </summary>
internal sealed class TestRecordingLogger : IServiceLogger
{
    public List<string> DebugMessages { get; } = new();
    public List<string> InfoMessages { get; } = new();
    public List<string> WarningMessages { get; } = new();
    public List<string> ErrorMessages { get; } = new();
    public List<Exception?> LoggedExceptions { get; } = new();

    public IEnumerable<string> AllMessages =>
        DebugMessages.Concat(InfoMessages).Concat(WarningMessages).Concat(ErrorMessages);

    public void LogDebug(string message) => DebugMessages.Add(message);
    public void LogInfo(string message) => InfoMessages.Add(message);
    public void LogWarning(string message) => WarningMessages.Add(message);
    public void LogError(string message, Exception? exception = null)
    {
        ErrorMessages.Add(message);
        LoggedExceptions.Add(exception);
    }
}

