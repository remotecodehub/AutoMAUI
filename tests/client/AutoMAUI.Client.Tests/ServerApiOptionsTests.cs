using AutoMAUI.Client.Shared.Api.Configuration;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies validation, normalization, credential redaction, and timeout bounds for <see cref="ServerApiOptions"/>.
/// </summary>
public sealed class ServerApiOptionsTests
{
    /// <summary>
    /// Verifies that valid HTTP and HTTPS addresses are normalized with a trailing slash.
    /// </summary>
    [Theory]
    [InlineData("http://localhost:5055", "http://localhost:5055/")]
    [InlineData("https://api.automaui.example/v1", "https://api.automaui.example/v1/")]
    [InlineData("https://api.automaui.example/", "https://api.automaui.example/")]
    public void TryGetValidatedBaseUri_NormalizesValidAddresses(string raw, string expected)
    {
        var options = new ServerApiOptions { BaseAddress = raw };

        var valid = options.TryGetValidatedBaseUri(out var uri, out var error);

        Assert.True(valid);
        Assert.Null(error);
        Assert.Equal(expected, uri?.AbsoluteUri);
    }

    /// <summary>
    /// Verifies that missing, malformed, non-HTTP, and credential-bearing URLs are rejected.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-uri")]
    [InlineData("ftp://api.automaui.example")]
    [InlineData("https://user:secret@api.automaui.example")]
    [InlineData("http://0.0.0.0:5055/")]
    public void TryGetValidatedBaseUri_RejectsInvalidOrUnsafeAddresses(string? raw)
    {
        var options = new ServerApiOptions { BaseAddress = raw };

        var valid = options.TryGetValidatedBaseUri(out var uri, out var error);

        Assert.False(valid);
        Assert.Null(uri);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    /// <summary>
    /// Verifies that <see cref="ServerApiOptions.GetSafeDisplayAddress"/> strips credentials and query parameters.
    /// </summary>
    [Fact]
    public void GetSafeDisplayAddress_StripsCredentialsAndQuery()
    {
        var options = new ServerApiOptions
        {
            BaseAddress = "https://user:secret@api.automaui.example:8443/base?token=abc#frag"
        };

        var display = options.GetSafeDisplayAddress();

        Assert.Equal("https://api.automaui.example:8443/base", display);
        Assert.DoesNotContain("user", display);
        Assert.DoesNotContain("secret", display);
        Assert.DoesNotContain("token", display);
    }

    /// <summary>
    /// Verifies that configured timeouts are clamped within safe bounds.
    /// </summary>
    [Fact]
    public void Timeouts_AreClampedToSafeBounds()
    {
        var low = new ServerApiOptions { RequestTimeoutSeconds = 0, HealthCheckTimeoutSeconds = -5 };
        var high = new ServerApiOptions { RequestTimeoutSeconds = 999, HealthCheckTimeoutSeconds = 999 };

        Assert.Equal(TimeSpan.FromSeconds(ServerApiOptions.MinTimeoutSeconds), low.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(ServerApiOptions.MinTimeoutSeconds), low.HealthCheckTimeout);
        Assert.Equal(TimeSpan.FromSeconds(ServerApiOptions.MaxRequestTimeoutSeconds), high.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(ServerApiOptions.MaxHealthCheckTimeoutSeconds), high.HealthCheckTimeout);
    }
}
