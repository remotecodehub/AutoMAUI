using AutoPackages.Abstractions;

namespace AutoPackages.Abstractions.Tests;

public class ServiceContractVersionTests
{
    [Fact]
    public void CurrentVersion_IsV1_0()
    {
        Assert.Equal("1.0", ServiceContractVersion.Current);
        Assert.Equal("1.0", ServiceContractVersion.V1_0);
    }

    [Fact]
    public void SupportedVersions_ContainsV1_0()
    {
        Assert.Contains(ServiceContractVersion.V1_0, ServiceContractVersion.SupportedVersions);
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData(" 1.0 ")]
    public void IsSupported_ReturnsTrue_ForValidVersion(string version)
    {
        Assert.True(ServiceContractVersion.IsSupported(version));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0.1")]
    [InlineData("0.2")]
    [InlineData("2.0")]
    [InlineData("v1.0")]
    [InlineData("invalid")]
    public void IsSupported_ReturnsFalse_ForUnsupportedVersion(string? version)
    {
        Assert.False(ServiceContractVersion.IsSupported(version));
    }

    [Fact]
    public void VersionDomains_AreExplicitlyDistinct()
    {
        // 1. Automation container format version: "0.1"
        const string formatVersion = "0.1";

        // 2. Service contract compatibility version: "1.0"
        var contractVersion = ServiceContractVersion.Current;

        // 3. SDK NuGet package version: "0.1.0"
        const string sdkPackageVersion = "0.1.0";

        // 4. Third-party plugin package version: "1.0.0"
        const string pluginPackageVersion = "1.0.0";

        // Verify that they are distinct semantic concepts and cannot be accidentally conflated
        Assert.NotEqual(formatVersion, contractVersion);
        Assert.NotEqual(sdkPackageVersion, contractVersion);
        Assert.NotEqual(sdkPackageVersion, pluginPackageVersion);
    }
}
