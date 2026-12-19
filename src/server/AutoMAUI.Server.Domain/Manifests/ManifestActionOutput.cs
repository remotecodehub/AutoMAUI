namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes a single declared output produced by a custom action in a registered manifest.
/// </summary>
/// <param name="Name">The output name.</param>
/// <param name="Type">The declared output data type.</param>
/// <param name="Description">Human-readable description of the output.</param>
/// <param name="Nullable">Whether the output may be null.</param>
public sealed record ManifestActionOutput(
    string Name,
    string Type,
    string Description,
    bool Nullable);
