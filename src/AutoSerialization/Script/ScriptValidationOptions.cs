using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Configurable options for automation script validation.
/// </summary>
public sealed class ScriptValidationOptions
{
    /// <summary>
    /// Logical or physical file path representing the source of the script.
    /// Default is "script.json".
    /// </summary>
    public string SourcePath { get; init; } = "script.json";

    /// <summary>
    /// Whether to validate the formatVersion property against supported format versions.
    /// Default is true.
    /// </summary>
    public bool ValidateFormatVersion { get; init; } = true;

    /// <summary>
    /// Custom set of supported format versions. Defaults to <see cref="PackageFormatVersion.SupportedVersions"/>.
    /// </summary>
    public IReadOnlySet<string>? SupportedFormatVersions { get; init; }

    /// <summary>
    /// Optional format migrators available during validation.
    /// </summary>
    public IReadOnlyList<IPackageFormatMigrator>? Migrators { get; init; }

    /// <summary>
    /// Whether an explicit entrypoint / start node is strictly required.
    /// Default is false (implicit first node or lowest order used when omitted).
    /// </summary>
    public bool RequireEntrypointNode { get; init; } = false;

    /// <summary>
    /// Whether to allow custom node kinds beyond standard built-in kinds.
    /// Default is false.
    /// </summary>
    public bool AllowCustomNodeKinds { get; init; } = false;

    /// <summary>
    /// Custom set of allowed node kinds when not allowing arbitrary custom kinds.
    /// If null, defaults to <see cref="ScriptNodeKinds.All"/>.
    /// </summary>
    public IReadOnlySet<string>? AllowedNodeKinds { get; init; }

    /// <summary>
    /// Supported variable types. Defaults to primitive types (string, int, boolean, double, decimal, object, array).
    /// </summary>
    public IReadOnlySet<string> SupportedVariableTypes { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "string", "int", "integer", "bool", "boolean", "double", "float", "decimal", "object", "array", "list", "any"
    };

    /// <summary>
    /// Optional callback to check if a referenced service is declared or available in the package.
    /// </summary>
    public Func<string, bool>? ServiceExists { get; init; }

    /// <summary>
    /// Optional root <see cref="AutomationManifest"/> providing package-scoped variable and environment declarations
    /// for cross-document validation (Issue #4).
    /// </summary>
    public AutomationManifest? Manifest { get; init; }

    /// <summary>
    /// Optional <see cref="AutomationTypeRegistry"/> for validating variable types, expressions, and custom service types.
    /// </summary>
    public AutomationTypeRegistry? TypeRegistry { get; init; }

    /// <summary>
    /// When <c>true</c>, variable references in node parameters and <c>assignToVariable</c> output declarations
    /// must resolve to declared variables. Defaults to <c>true</c> when <see cref="Manifest"/> is provided.
    /// </summary>
    public bool? RequireDeclaredVariables { get; init; }
}

