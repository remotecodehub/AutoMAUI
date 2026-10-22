namespace AutoSerialization;

/// <summary>
/// Declares an asset or static resource bundled with the automation package.
/// </summary>
public sealed record AutomationAssetDeclaration
{
    /// <summary>
    /// Identifier or logical name for this asset.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Safe relative path to the asset within the package (e.g. "assets/invoice-template.docx").
    /// </summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Optional human-readable description of the asset.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Optional MIME or content type of the asset (e.g. "application/pdf").
    /// </summary>
    public string? ContentType { get; init; }
}

