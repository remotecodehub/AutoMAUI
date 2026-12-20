namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Immutable temporary execution notebook artifact derived from a validated source notebook
/// without mutating the repository or container source file.
/// </summary>
/// <param name="ExecutionNotebookPath">Temporary BOM-free UTF-8 <c>.ipynb</c> file passed to <c>colab exec</c>.</param>
/// <param name="ExpectedOutputNotebookPath">Output notebook path (<c>&lt;stem&gt;_output.ipynb</c>) created by <c>google-colab-cli</c>.</param>
/// <param name="SourceNotebookPath">Resolved path of the immutable source notebook.</param>
/// <param name="SourceSha256">SHA-256 digest of the exact source notebook bytes.</param>
/// <param name="SourceByteLength">Byte length of the source notebook.</param>
/// <param name="ExecutionSha256">SHA-256 digest of the exact bytes written to <paramref name="ExecutionNotebookPath"/>.</param>
/// <param name="ExecutionByteLength">Byte length of the written execution notebook.</param>
/// <param name="ExecutedCellCount">Number of cells included in the execution copy.</param>
internal sealed record ColabExecutionNotebookArtifact(
    string ExecutionNotebookPath,
    string ExpectedOutputNotebookPath,
    string SourceNotebookPath,
    string SourceSha256,
    long SourceByteLength,
    string ExecutionSha256,
    long ExecutionByteLength,
    int ExecutedCellCount);
