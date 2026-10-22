using System.Text.Json.Serialization;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Authoritative metadata and configuration manifest for an AutoMAUI automation package (root index.json).
/// </summary>
public sealed class AutomationManifest
{
    /// <summary>
    /// Optional JSON schema reference.
    /// </summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>
    /// Automation package format version. Required. Default is "0.1".
    /// </summary>
    public string FormatVersion { get; init; } = PackageFormatVersion.Current;

    /// <summary>
    /// Unique automation package identifier (e.g. "my-org.invoice-processor").
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Semantic version of the automation package (e.g. "1.0.0").
    /// </summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>
    /// Human-readable title or name of the automation.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Human-readable description of the automation.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Author or authors of the automation.
    /// </summary>
    public IReadOnlyList<string> Authors { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Descriptive tags for categorizing the automation.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Primary entrypoint (graph or script) for automation execution.
    /// </summary>
    public AutomationEntrypoint? Entrypoint { get; init; }

    /// <summary>
    /// Additional or alternative entrypoints declared by the automation package.
    /// </summary>
    public IReadOnlyList<AutomationEntrypoint> Entrypoints { get; init; } = Array.Empty<AutomationEntrypoint>();

    /// <summary>
    /// Execution settings and runtime constraints.
    /// </summary>
    public AutomationExecutionSettings? Execution { get; init; }

    /// <summary>
    /// Declared runtime service package dependencies.
    /// </summary>
    public IReadOnlyList<AutomationDependency> Dependencies { get; init; } = Array.Empty<AutomationDependency>();

    /// <summary>
    /// Declared variables used by the automation workflow.
    /// </summary>
    public IReadOnlyList<AutomationVariableDeclaration> Variables { get; init; } = Array.Empty<AutomationVariableDeclaration>();

    /// <summary>
    /// Declared environment variables required or consumed by the automation.
    /// </summary>
    public IReadOnlyList<AutomationEnvironmentVariableDeclaration> Environment { get; init; } = Array.Empty<AutomationEnvironmentVariableDeclaration>();

    /// <summary>
    /// Declared secrets required by the automation, without storing secret values.
    /// </summary>
    public IReadOnlyList<AutomationSecretDeclaration> Secrets { get; init; } = Array.Empty<AutomationSecretDeclaration>();

    /// <summary>
    /// Declared assets and bundled static resources.
    /// </summary>
    public IReadOnlyList<AutomationAssetDeclaration> Assets { get; init; } = Array.Empty<AutomationAssetDeclaration>();

    /// <summary>
    /// Arbitrary user-defined metadata properties.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object?> AdditionalData { get; init; } = new Dictionary<string, object?>(StringComparer.Ordinal);
}

