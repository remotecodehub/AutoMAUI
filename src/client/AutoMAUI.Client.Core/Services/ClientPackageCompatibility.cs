using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Evaluates declared package platform compatibility without installing or executing packages.</summary>
public static class ClientPackageCompatibility
{
    /// <summary>Checks host platform compatibility and returns a safe availability state.</summary>
    public static ClientPackageAvailability Evaluate(ClientPackageMetadata package, ClientHostKind host, bool isRegistered, bool isInstalled, bool isDisabled = false, bool isDeprecated = false, string? installedVersion = null, string? serverVersion = null, bool hasAuthorizedClientAdapter = false)
    {
        ArgumentNullException.ThrowIfNull(package);
        var platform = host switch
        {
            ClientHostKind.WebAssembly => "browser-wasm",
            ClientHostKind.MauiMobile => OperatingSystem.IsIOS() ? "ios" : "android",
            _ when OperatingSystem.IsWindows() => "windows-x64",
            _ when OperatingSystem.IsLinux() => "linux-x64",
            _ when OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() => "macos-arm64",
            _ => "unknown"
        };
        var serverCompatible = (string.IsNullOrWhiteSpace(package.MinimumServerVersion) || PublicManifestCompatibility.CompareVersions(serverVersion, package.MinimumServerVersion) >= 0) &&
            (string.IsNullOrWhiteSpace(package.MaximumServerVersion) || PublicManifestCompatibility.CompareVersions(serverVersion, package.MaximumServerVersion) <= 0);
        var compatible = serverCompatible && package.SupportedPlatforms.Contains(platform, StringComparer.OrdinalIgnoreCase) &&
            !(host == ClientHostKind.WebAssembly && package.DistributionType is "dotnet-tool" or "dnx-tool" or "cli-tool");
        var updateAvailable = isInstalled && Version.TryParse(package.Version.Split('-', '+')[0], out var available) &&
            Version.TryParse(installedVersion?.Split('-', '+')[0], out var installed) && available > installed;
        var state = !compatible ? ClientPackageState.Incompatible : isDisabled ? ClientPackageState.Disabled : isDeprecated ? ClientPackageState.Deprecated : updateAvailable ? ClientPackageState.UpdateAvailable : isInstalled ? ClientPackageState.Installed : ClientPackageState.Missing;
        var executable = host != ClientHostKind.WebAssembly && isRegistered && isInstalled && compatible && !isDisabled && !isDeprecated && hasAuthorizedClientAdapter && package.ExecutionTarget == "client-hosted";
        return new ClientPackageAvailability(state, isRegistered, isInstalled, compatible, executable,
            executable ? "A compatible client implementation is present; Server authorization and an approved adapter are still required." : !compatible ? $"Package does not support {platform}." : isInstalled ? "The implementation is installed, but this host has no approved execution adapter." : "The manifest is registered; no local implementation was discovered.");
    }
}
