using System.Text.Json;

namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Represents the read-only public AutoMAUI root manifest.</summary>
public sealed record PublicManifestDocument
{
    /// <summary>Gets or initializes the root format identifier.</summary>
    public string Format { get; init; } = string.Empty;
    /// <summary>Gets or initializes the root JSON schema version.</summary>
    public string SchemaVersion { get; init; } = string.Empty;
    /// <summary>Gets or initializes the published manifest version.</summary>
    public string ManifestVersion { get; init; } = string.Empty;
    /// <summary>Gets or initializes built-in package metadata.</summary>
    public JsonElement BuiltInPackage { get; init; }
    /// <summary>Gets or initializes the custom manifest validation contract.</summary>
    public JsonElement ManifestValidation { get; init; }
    /// <summary>Gets or initializes built-in components declared by the built-in package.</summary>
    public IReadOnlyList<PublicManifestComponent> Components { get; init; } = [];
}

/// <summary>A versioned component declared by the canonical built-in package.</summary>
public sealed record PublicManifestComponent(string Id, string Version, JsonElement Compatibility);
