using System.Text.Json;
using AutoMAUI.Client.Shared.Api.Configuration;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Deterministically validates MAUI and WebAssembly development and production API configuration files
/// without requiring a running AutoMAUI Server instance.
/// </summary>
public sealed class DevelopmentApiConfigurationTests
{
    /// <summary>
    /// The canonical LAN API base address required for all AutoMAUI Client development hosts.
    /// </summary>
    private const string ExpectedDevelopmentBaseAddress = "http://192.168.3.2:5055/";

    /// <summary>
    /// Forbidden hostnames and addresses that must never appear in development client API configuration.
    /// </summary>
    private static readonly string[] ForbiddenDevelopmentHosts =
    [
        "localhost",
        "127.0.0.1",
        "10.0.2.2",
        "0.0.0.0"
    ];

    /// <summary>
    /// Verifies that MAUI development configuration resolves to <c>http://192.168.3.2:5055/</c>.
    /// </summary>
    [Fact]
    public void MauiDevelopmentConfig_ResolvesToLanDevelopmentAddress()
    {
        var rawPath = GetRepoFile("src/client/AutoMAUI.Client/Resources/Raw/appsettings.Development.json");
        var options = LoadServerApiOptions(rawPath);

        Assert.True(options.TryGetValidatedBaseUri(out var uri, out var error), error);
        Assert.Equal(ExpectedDevelopmentBaseAddress, uri!.AbsoluteUri);
    }

    /// <summary>
    /// Verifies that WebAssembly development configuration resolves to <c>http://192.168.3.2:5055/</c>.
    /// </summary>
    [Fact]
    public void WebAssemblyDevelopmentConfig_ResolvesToLanDevelopmentAddress()
    {
        var webPath = GetRepoFile("src/client/AutoMAUI.Client.Web/wwwroot/appsettings.Development.json");
        var options = LoadServerApiOptions(webPath);

        Assert.True(options.TryGetValidatedBaseUri(out var uri, out var error), error);
        Assert.Equal(ExpectedDevelopmentBaseAddress, uri!.AbsoluteUri);
    }

    /// <summary>
    /// Verifies that neither MAUI nor WebAssembly development configuration contains forbidden localhost or emulator aliases.
    /// </summary>
    [Theory]
    [InlineData("src/client/AutoMAUI.Client/Resources/Raw/appsettings.Development.json")]
    [InlineData("src/client/AutoMAUI.Client.Web/wwwroot/appsettings.Development.json")]
    public void DevelopmentConfigs_DoNotContainForbiddenHostsOrAliases(string relativePath)
    {
        var fullPath = GetRepoFile(relativePath);
        var rawJson = File.ReadAllText(fullPath);

        foreach (var forbidden in ForbiddenDevelopmentHosts)
        {
            Assert.DoesNotContain(forbidden, rawJson, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("AndroidEmulatorBaseAddress", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that production configuration files remain independent and do not inherit the development LAN address.
    /// </summary>
    [Theory]
    [InlineData("src/client/AutoMAUI.Client/Resources/Raw/appsettings.json")]
    [InlineData("src/client/AutoMAUI.Client.Web/wwwroot/appsettings.json")]
    public void ProductionConfigs_DoNotInheritDevelopmentLanAddress(string relativePath)
    {
        var fullPath = GetRepoFile(relativePath);
        var rawJson = File.ReadAllText(fullPath);
        var options = LoadServerApiOptions(fullPath);

        Assert.DoesNotContain("192.168.3.2", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.True(string.IsNullOrWhiteSpace(options.BaseAddress));
    }

    /// <summary>
    /// Loads the <c>ServerApi</c> section from a JSON configuration file.
    /// </summary>
    /// <param name="filePath">The absolute path to the JSON file.</param>
    /// <returns>The parsed <see cref="ServerApiOptions"/>.</returns>
    private static ServerApiOptions LoadServerApiOptions(string filePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(filePath));
        var section = document.RootElement.GetProperty(ServerApiOptions.SectionName);

        return new ServerApiOptions
        {
            BaseAddress = section.TryGetProperty(nameof(ServerApiOptions.BaseAddress), out var baseAddr)
                ? baseAddr.GetString()
                : null,
            RequestTimeoutSeconds = section.TryGetProperty(nameof(ServerApiOptions.RequestTimeoutSeconds), out var reqTimeout)
                ? reqTimeout.GetInt32()
                : ServerApiOptions.DefaultRequestTimeoutSeconds,
            HealthCheckTimeoutSeconds = section.TryGetProperty(nameof(ServerApiOptions.HealthCheckTimeoutSeconds), out var healthTimeout)
                ? healthTimeout.GetInt32()
                : ServerApiOptions.DefaultHealthCheckTimeoutSeconds
        };
    }

    /// <summary>
    /// Resolves a repository-relative path by walking upward from the test assembly directory to <c>AutoMAUI.slnx</c>.
    /// </summary>
    /// <param name="relativePath">The repository-relative path using forward slashes.</param>
    /// <returns>The resolved absolute file path.</returns>
    private static string GetRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AutoMAUI.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var fullPath = Path.Combine(directory!.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"Expected configuration file at '{fullPath}'.");
        return fullPath;
    }
}
