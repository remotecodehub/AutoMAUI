namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Deterministic validation result for a Jupyter notebook (<c>.ipynb</c>) used by Google Colab provisioning.
/// </summary>
/// <param name="IsValid">Whether the notebook passed all encoding, JSON, nbformat, and required-cell checks.</param>
/// <param name="ResolvedPath">Deterministic filesystem path of the validated notebook.</param>
/// <param name="ByteLength">Exact byte length of the validated file.</param>
/// <param name="Sha256">Lowercase hexadecimal SHA-256 digest of the exact validated bytes, when readable.</param>
/// <param name="HasUtf8Bom">Whether the file started with a UTF-8 byte order mark (<c>EF BB BF</c>).</param>
/// <param name="NbFormat">Parsed <c>nbformat</c> major version, if present.</param>
/// <param name="NbFormatMinor">Parsed <c>nbformat_minor</c> version, if present.</param>
/// <param name="CellCount">Total number of cells in the notebook.</param>
/// <param name="CodeCellCount">Number of <c>code</c> cells in the notebook.</param>
/// <param name="CodeCellIds">Ordered list of validated <c>code</c> cell identifiers.</param>
/// <param name="ErrorCode">Stable machine-readable error code when <paramref name="IsValid"/> is <see langword="false"/>.</param>
/// <param name="ErrorMessage">Safe, actionable diagnostic message when <paramref name="IsValid"/> is <see langword="false"/>.</param>
internal sealed record ColabNotebookValidationResult(
    bool IsValid,
    string ResolvedPath,
    long ByteLength,
    string? Sha256,
    bool HasUtf8Bom,
    int? NbFormat,
    int? NbFormatMinor,
    int CellCount,
    int CodeCellCount,
    IReadOnlyList<string> CodeCellIds,
    string? ErrorCode = null,
    string? ErrorMessage = null);
