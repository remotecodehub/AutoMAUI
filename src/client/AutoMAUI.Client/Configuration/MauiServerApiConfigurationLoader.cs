using System.Text.Json;
using AutoMAUI.Client.Shared.Api.Configuration;

namespace AutoMAUI.Client.Configuration;

/// <summary>
/// Loads environment-specific <see cref="ServerApiOptions"/> from bundled MAUI raw assets
/// and optional launch-time environment overrides without platform-specific localhost aliasing.
/// </summary>
internal static class MauiServerApiConfigurationLoader
{
    /// <summary>
    /// Optional environment variable name allowing explicit API base address override at launch time.
    /// </summary>
    private const string BaseAddressEnvironmentVariable = "AUTOMAUICLIENT_SERVERAPI_BASEADDRESS";

    /// <summary>
    /// Loads and resolves <see cref="ServerApiOptions"/> for the current MAUI build configuration.
    /// </summary>
    /// <returns>The resolved <see cref="ServerApiOptions"/>.</returns>
    public static ServerApiOptions Load()
    {
        var merged = new RawServerApiConfig();

        MergeAsset(merged, "appsettings.json");
#if DEBUG
        MergeAsset(merged, "appsettings.Development.json");
#endif

        var envOverride = Environment.GetEnvironmentVariable(BaseAddressEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(envOverride))
        {
            merged.BaseAddress = envOverride.Trim();
        }

        return new ServerApiOptions
        {
            BaseAddress = string.IsNullOrWhiteSpace(merged.BaseAddress) ? null : merged.BaseAddress.Trim(),
            RequestTimeoutSeconds = merged.RequestTimeoutSeconds ?? ServerApiOptions.DefaultRequestTimeoutSeconds,
            HealthCheckTimeoutSeconds = merged.HealthCheckTimeoutSeconds ?? ServerApiOptions.DefaultHealthCheckTimeoutSeconds
        };
    }

    /// <summary>
    /// Reads a bundled JSON asset from <c>Resources/Raw</c> and merges its <c>ServerApi</c> section.
    /// </summary>
    /// <param name="target">The configuration accumulator.</param>
    /// <param name="assetName">The logical raw asset filename.</param>
    private static void MergeAsset(RawServerApiConfig target, string assetName)
    {
        try
        {
            using var stream = FileSystem.Current.OpenAppPackageFileAsync(assetName).GetAwaiter().GetResult();
            using var document = JsonDocument.Parse(stream);

            if (!document.RootElement.TryGetProperty(ServerApiOptions.SectionName, out var section) ||
                section.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (section.TryGetProperty(nameof(ServerApiOptions.BaseAddress), out var baseAddressElement) &&
                baseAddressElement.ValueKind == JsonValueKind.String)
            {
                var value = baseAddressElement.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    target.BaseAddress = value;
                }
            }

            if (section.TryGetProperty(nameof(ServerApiOptions.RequestTimeoutSeconds), out var requestTimeoutElement) &&
                requestTimeoutElement.TryGetInt32(out var requestTimeout))
            {
                target.RequestTimeoutSeconds = requestTimeout;
            }

            if (section.TryGetProperty(nameof(ServerApiOptions.HealthCheckTimeoutSeconds), out var healthTimeoutElement) &&
                healthTimeoutElement.TryGetInt32(out var healthTimeout))
            {
                target.HealthCheckTimeoutSeconds = healthTimeout;
            }
        }
        catch (FileNotFoundException)
        {
            // Optional environment-specific configuration file is not present.
        }
        catch (JsonException)
        {
            // Ignore malformed optional configuration rather than crashing application startup.
        }
    }

    /// <summary>
    /// Internal mutable bag used while merging layered raw JSON configuration assets.
    /// </summary>
    private sealed class RawServerApiConfig
    {
        /// <summary>
        /// Gets or sets the configured server base address.
        /// </summary>
        public string? BaseAddress { get; set; }

        /// <summary>
        /// Gets or sets the request timeout in seconds.
        /// </summary>
        public int? RequestTimeoutSeconds { get; set; }

        /// <summary>
        /// Gets or sets the health check timeout in seconds.
        /// </summary>
        public int? HealthCheckTimeoutSeconds { get; set; }
    }
}
