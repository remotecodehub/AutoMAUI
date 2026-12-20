namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Structured, secret-free diagnostic summary extracted from the <c>&lt;stem&gt;_output.ipynb</c>
/// artifact produced by <c>google-colab-cli exec</c>.
/// </summary>
/// <param name="FailingCellIndex">Zero-based index of the first cell that produced an error output, if any.</param>
/// <param name="FailingCellId">Cell <c>id</c> of the failing cell, if available.</param>
/// <param name="ExceptionType">Python exception class name (<c>ename</c>), if available.</param>
/// <param name="ExceptionValue">Sanitized Python exception message (<c>evalue</c>), if available.</param>
/// <param name="SanitizedTraceback">Sanitized traceback excerpt, if available.</param>
/// <param name="StructuredErrorCode">Explicit <c>AUTOMAUI_ERR=&lt;CODE&gt;</c> marker emitted by the notebook, if present.</param>
/// <param name="ReadyEndpoint">Verified endpoint URL from <c>AUTOMAUI_READY endpoint=&lt;url&gt;</c>, if present.</param>
/// <param name="ReadyModel">Verified model identifier from <c>AUTOMAUI_READY ... model=&lt;id&gt;</c>, if present.</param>
/// <param name="ExecutedCellIds">Ordered list of code cell identifiers that executed or emitted output.</param>
/// <param name="SanitizedStreamExcerpt">Sanitized combined stdout/stderr excerpt from executed cells.</param>
internal sealed record ColabOutputNotebookDiagnostic(
    int? FailingCellIndex,
    string? FailingCellId,
    string? ExceptionType,
    string? ExceptionValue,
    string? SanitizedTraceback,
    string? StructuredErrorCode,
    string? ReadyEndpoint,
    string? ReadyModel,
    IReadOnlyList<string> ExecutedCellIds,
    string? SanitizedStreamExcerpt);
