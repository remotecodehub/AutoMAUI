using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Configuration options controlling manifest validation behavior and rules.
/// </summary>
public sealed class ManifestValidationOptions
{
    /// <summary>
    /// Whether package identity ('id' and 'version') is strictly required.
    /// Default is true for manifest validation.
    /// </summary>
    public bool RequireIdentity { get; init; } = true;

    /// <summary>
    /// Whether to validate the formatVersion field against the format versioning policy.
    /// Default is true.
    /// </summary>
    public bool ValidateFormatVersion { get; init; } = true;

    /// <summary>
    /// Supported format versions. Defaults to <see cref="PackageFormatVersion.SupportedVersions"/> ({"0.1"}).
    /// </summary>
    public IReadOnlySet<string>? SupportedFormatVersions { get; init; }

    /// <summary>
    /// Optional format migrators available during validation.
    /// </summary>
    public IReadOnlyList<IPackageFormatMigrator>? Migrators { get; init; }

    /// <summary>
    /// Set of allowed entrypoint kind identifiers.
    /// Default is {"graph", "script"}.
    /// </summary>
    public IReadOnlySet<string> SupportedEntrypointKinds { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "graph",
        "script"
    };

    /// <summary>
    /// Set of recognized variable types.
    /// </summary>
    public IReadOnlySet<string> SupportedVariableTypes { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "string", "int", "integer", "long", "float", "double", "decimal",
        "bool", "boolean", "object", "json", "array", "datetime", "guid", "byte[]"
    };

    /// <summary>
    /// Optional callback to check whether a package-relative path exists in the target container.
    /// When provided, referenced entrypoint and asset files are verified for existence.
    /// </summary>
    public Func<string, bool>? FileExists { get; init; }

    /// <summary>
    /// Source path or name used in diagnostic messages. Default is "index.json".
    /// </summary>
    public string SourcePath { get; init; } = "index.json";

    /// <summary>
    /// Optional type registry for validating custom structured variable types.
    /// </summary>
    public AutomationTypeRegistry? TypeRegistry { get; init; }

    /// <summary>
    /// Whether custom structured <c>service/...</c> variable types must be registered in <see cref="TypeRegistry"/>.
    /// </summary>
    public bool RequireRegisteredCustomTypes { get; init; }

    /// <summary>
    /// Whether variable <c>environmentVariable</c> references must be declared in the manifest's <c>environment</c> section.
    /// </summary>
    public bool RequireDeclaredEnvironmentVariables { get; init; }
}

