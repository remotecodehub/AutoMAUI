using AutoPackages.Abstractions.Context;
using AutoSerialization.Secrets;
using AutoSerialization.Secrets.Providers.HashicorpVault;
using NSubstitute;
using Xunit;

namespace AutoSerialization.Tests;

public class SecretMaskerAndSecurityTests
{
    [Fact]
    public void SecretMasker_Masks_RegisteredSecretsWithAsterisks()
    {
        var masker = new SecretMasker();
        masker.RegisterSecret("super-secret-password");
        masker.RegisterSecret("another-api-key");

        string input = "User logged in with super-secret-password and apiKey another-api-key!";
        string masked = masker.Mask(input);

        Assert.DoesNotContain("super-secret-password", masked);
        Assert.DoesNotContain("another-api-key", masked);
        Assert.Equal("User logged in with *** and apiKey ***!", masked);
    }

    [Fact]
    public void SecretMasker_ReplacesLongerSecretsFirst_ToAvoidSubstrings()
    {
        var masker = new SecretMasker();
        masker.RegisterSecret("token");
        masker.RegisterSecret("token-super-long");

        string input = "Auth: token-super-long";
        string masked = masker.Mask(input);

        Assert.Equal("Auth: ***", masked);
        Assert.DoesNotContain("token-super-long", masked);
    }

    [Fact]
    public void SecretMasker_IgnoresShortStrings_ToAvoidOvermasking()
    {
        var masker = new SecretMasker();
        masker.RegisterSecret("a");
        masker.RegisterSecret("12");
        masker.RegisterSecret(null);
        masker.RegisterSecret("   ");

        string input = "This is a test with 12 items.";
        string masked = masker.Mask(input);

        Assert.Equal(input, masked);
        Assert.False(masker.ContainsSecret(input));
    }

    [Fact]
    public void SecretMasker_ContainsSecret_DetectsRegisteredSecrets()
    {
        var masker = new SecretMasker();
        masker.RegisterSecret("secret-value-xyz");

        Assert.True(masker.ContainsSecret("Log line containing secret-value-xyz here"));
        Assert.False(masker.ContainsSecret("Log line with ordinary information"));
    }

    [Fact]
    public void MaskingServiceLogger_RedactsSecrets_AcrossAllLogLevels()
    {
        var innerLogger = Substitute.For<IServiceLogger>();
        var masker = new SecretMasker();
        masker.RegisterSecret("sensitive-token-1234");

        var maskingLogger = new MaskingServiceLogger(innerLogger, masker);

        maskingLogger.LogDebug("Debug trace: sensitive-token-1234");
        maskingLogger.LogInfo("Info message: sensitive-token-1234");
        maskingLogger.LogWarning("Warning: sensitive-token-1234 is expiring");
        maskingLogger.LogError("Error with sensitive-token-1234", new InvalidOperationException("Failure"));

        innerLogger.Received(1).LogDebug("Debug trace: ***");
        innerLogger.Received(1).LogInfo("Info message: ***");
        innerLogger.Received(1).LogWarning("Warning: *** is expiring");
        innerLogger.Received(1).LogError("Error with ***", Arg.Any<InvalidOperationException>());
    }

    [Fact]
    public void SecretResolutionResult_ToString_RedactsSecretValue()
    {
        var reference = SecretReference.Parse("ApiKey", "vault/keys/api");
        var result = SecretResolutionResult.Success(reference, "super-secret-plaintext-value");

        string str = result.ToString();

        Assert.DoesNotContain("super-secret-plaintext-value", str);
        Assert.Contains("[REDACTED]", str);
        Assert.Contains("ApiKey", str);
        Assert.Contains("Success", str);
    }

    [Fact]
    public void HashicorpVaultConfiguration_ToString_RedactsToken()
    {
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://vault.corp:8200"),
            Token = "hvs.secret-vault-root-token-999"
        };

        string str = config.ToString();

        Assert.DoesNotContain("hvs.secret-vault-root-token-999", str);
        Assert.Contains("[REDACTED]", str);
        Assert.Contains("http://vault.corp:8200", str);
    }

    [Fact]
    public void HashicorpVaultConfiguration_ToString_ShowsNotSet_WhenTokenIsNull()
    {
        var config = new HashicorpVaultConfiguration
        {
            Token = null
        };

        string str = config.ToString();

        Assert.Contains("[NOT SET]", str);
    }

    [Fact]
    public void SecretResolutionResult_ErrorDiagnostics_NeverContainSecretValues()
    {
        var reference = SecretReference.Parse("DbPassword", "vault/db#password");
        var notFound = SecretResolutionResult.NotFound(reference, "vault", "Secret 'DbPassword' could not be resolved.");
        var authFailed = SecretResolutionResult.AuthenticationFailed(reference, "vault", "Authentication failed for 'vault'.");
        var unavailable = SecretResolutionResult.ProviderUnavailable(reference, "vault", "Vault is unavailable at 'http://vault:8200'.");

        Assert.NotNull(notFound.Diagnostic);
        Assert.NotNull(authFailed.Diagnostic);
        Assert.NotNull(unavailable.Diagnostic);

        Assert.Equal("DbPassword", notFound.Diagnostic.Path);
        Assert.Equal("DbPassword", authFailed.Diagnostic.Path);
        Assert.Equal("DbPassword", unavailable.Diagnostic.Path);

        Assert.Equal(SecretDiagnosticCodes.SecretNotFound, notFound.Diagnostic.Code);
        Assert.Equal(SecretDiagnosticCodes.SecretAuthenticationFailed, authFailed.Diagnostic.Code);
        Assert.Equal(SecretDiagnosticCodes.SecretProviderUnavailable, unavailable.Diagnostic.Code);
    }
}
