namespace AutoMAUI.Server.Host;

/// <summary>
/// Resolves and validates whether interactive Scalar API documentation and OpenAPI HTTP endpoints are enabled.
/// </summary>
internal static class ScalarConfigurationResolver
{
    /// <summary>
    /// Flat environment variable name controlling Scalar REST API documentation exposure.
    /// </summary>
    internal const string EnvironmentVariableName = "AUTOMAI_SCALAR_ENABLED";

    /// <summary>
    /// Hierarchical configuration key controlling Scalar REST API documentation exposure.
    /// </summary>
    internal const string ConfigurationKey = "Server:ScalarEnabled";

    /// <summary>
    /// Route prefix at which the Scalar UI is exposed when enabled.
    /// </summary>
    internal const string ScalarRoutePrefix = "/scalar";

    /// <summary>
    /// Resolves whether Scalar interactive documentation endpoints should be mapped for the current environment.
    /// Defaults to <see langword="true"/> in Development and <see langword="false"/> in Production/non-Development environments.
    /// Rejects non-boolean values with an explicit <see cref="InvalidOperationException"/>.
    /// </summary>
    /// <param name="configuration">The application configuration root.</param>
    /// <param name="environment">The current hosting environment.</param>
    /// <returns><see langword="true"/> if Scalar endpoints should be mapped; otherwise <see langword="false"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a configured value is not a valid boolean (<c>true</c> or <c>false</c>).</exception>
    internal static bool IsScalarEnabled(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var envRaw = configuration[EnvironmentVariableName];
        if (envRaw is not null)
        {
            return ParseStrictBoolean(envRaw, EnvironmentVariableName);
        }

        var sectionRaw = configuration[ConfigurationKey];
        if (sectionRaw is not null)
        {
            return ParseStrictBoolean(sectionRaw, ConfigurationKey);
        }

        return environment.IsDevelopment();
    }

    /// <summary>
    /// Parses a strict boolean configuration value (<c>true</c> or <c>false</c>, case-insensitive).
    /// </summary>
    /// <param name="rawValue">The raw configuration string.</param>
    /// <param name="keyName">The configuration key name for diagnostics.</param>
    /// <returns>The parsed boolean value.</returns>
    private static bool ParseStrictBoolean(string rawValue, string keyName)
    {
        var trimmed = rawValue.Trim();
        if (bool.TryParse(trimmed, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException(
            $"Invalid boolean configuration value '{rawValue}' for '{keyName}'. Expected 'true' or 'false'.");
    }
}
