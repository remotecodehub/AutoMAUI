using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Deterministic validator, BOM-free execution copy builder, and output-notebook diagnostic parser
/// for Google Colab Jupyter notebooks (<c>.ipynb</c>).
/// </summary>
internal static partial class ColabNotebookValidator
{
    /// <summary>
    /// Strict UTF-8 encoding that never emits a UTF-8 byte order mark (BOM) and rejects invalid byte sequences.
    /// <c>google-colab-cli</c> opens notebooks with Python <c>encoding="utf-8"</c> (not <c>utf-8-sig</c>),
    /// so emitting a BOM causes <c>nbformat.reader.NotJSONError</c>.
    /// </summary>
    internal static readonly UTF8Encoding Utf8NoBom = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private static readonly HashSet<string> AllowedCellTypes = new(StringComparer.Ordinal)
    {
        "code",
        "markdown",
        "raw"
    };

    /// <summary>Matches structured <c>AUTOMAUI_ERR=CODE</c> markers emitted by notebook cells.</summary>
    [GeneratedRegex(@"AUTOMAUI_ERR=(?<codeId>[A-Z0-9_]+)", RegexOptions.CultureInvariant)]
    private static partial Regex StructuredErrorRegex();

    /// <summary>Matches structured <c>AUTOMAUI_READY endpoint=https://... model=...</c> markers emitted by the verify cell.</summary>
    [GeneratedRegex(@"AUTOMAUI_READY\s+endpoint=(?<endpoint>https://[^\s]+)(?:\s+model=(?<model>[^\s]+))?", RegexOptions.CultureInvariant)]
    private static partial Regex ReadyMarkerRegex();

    /// <summary>Matches ANSI escape sequences in Python tracebacks so stored diagnostics remain clean plain text.</summary>
    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex AnsiEscapeRegex();

    /// <summary>
    /// Validates a notebook file on disk before allocating a Colab runtime.
    /// </summary>
    /// <param name="notebookPath">Resolved filesystem path of the notebook.</param>
    /// <param name="requiredCellIds">Required <c>code</c> cell identifiers that must be present and non-empty.</param>
    /// <param name="rejectUtf8Bom">When <see langword="true"/>, rejects files prefixed with a UTF-8 BOM.</param>
    /// <returns>A deterministic validation result including byte size and SHA-256 digest.</returns>
    internal static ColabNotebookValidationResult ValidateFile(
        string notebookPath,
        IReadOnlyList<string> requiredCellIds,
        bool rejectUtf8Bom = true)
    {
        if (string.IsNullOrWhiteSpace(notebookPath) || !File.Exists(notebookPath))
        {
            return new ColabNotebookValidationResult(
                IsValid: false,
                ResolvedPath: notebookPath ?? string.Empty,
                ByteLength: 0,
                Sha256: null,
                HasUtf8Bom: false,
                NbFormat: null,
                NbFormatMinor: null,
                CellCount: 0,
                CodeCellCount: 0,
                CodeCellIds: [],
                ErrorCode: "COLAB_NOTEBOOK_NOT_FOUND",
                ErrorMessage: $"Colab notebook was not found at '{notebookPath}'.");
        }

        byte[] rawBytes;
        try
        {
            rawBytes = File.ReadAllBytes(notebookPath);
        }
        catch (IOException ex)
        {
            return new ColabNotebookValidationResult(
                IsValid: false,
                ResolvedPath: notebookPath,
                ByteLength: 0,
                Sha256: null,
                HasUtf8Bom: false,
                NbFormat: null,
                NbFormatMinor: null,
                CellCount: 0,
                CodeCellCount: 0,
                CodeCellIds: [],
                ErrorCode: "COLAB_NOTEBOOK_UNREADABLE",
                ErrorMessage: $"Colab notebook at '{notebookPath}' could not be read: {ex.Message}");
        }

        return ValidateBytes(rawBytes, notebookPath, requiredCellIds, rejectUtf8Bom);
    }

    /// <summary>
    /// Validates exact notebook bytes for UTF-8 encoding, absence of UTF-8 BOM, valid JSON,
    /// nbformat v4 structure, cell schema, unique cell IDs, valid <c>source</c>, and required AutoMAUI code cells.
    /// </summary>
    /// <param name="rawBytes">Exact raw bytes of the notebook.</param>
    /// <param name="resolvedPath">Path label used in diagnostics.</param>
    /// <param name="requiredCellIds">Required <c>code</c> cell identifiers.</param>
    /// <param name="rejectUtf8Bom">Whether a leading UTF-8 BOM (<c>EF BB BF</c>) should fail validation.</param>
    /// <returns>A deterministic validation result.</returns>
    internal static ColabNotebookValidationResult ValidateBytes(
        byte[] rawBytes,
        string resolvedPath,
        IReadOnlyList<string> requiredCellIds,
        bool rejectUtf8Bom = true)
    {
        ArgumentNullException.ThrowIfNull(rawBytes);
        ArgumentNullException.ThrowIfNull(requiredCellIds);

        var sha256 = ComputeSha256Hex(rawBytes);
        var byteLength = rawBytes.LongLength;

        if (byteLength == 0)
        {
            return Invalid(resolvedPath, byteLength, sha256, hasBom: false, null, null, 0, 0, [],
                "COLAB_NOTEBOOK_EMPTY",
                $"Colab notebook at '{resolvedPath}' is empty (0 bytes).");
        }

        var hasBom = rawBytes.Length >= 3 &&
                     rawBytes[0] == 0xEF &&
                     rawBytes[1] == 0xBB &&
                     rawBytes[2] == 0xBF;

        if (hasBom && rejectUtf8Bom)
        {
            return Invalid(resolvedPath, byteLength, sha256, hasBom: true, null, null, 0, 0, [],
                "COLAB_NOTEBOOK_BOM_DETECTED",
                $"Colab notebook at '{resolvedPath}' starts with a UTF-8 BOM (EF BB BF). Notebooks must be UTF-8 without BOM for google-colab-cli/nbformat compatibility.");
        }

        string text;
        try
        {
            var span = hasBom ? rawBytes.AsSpan(3) : rawBytes.AsSpan();
            text = Utf8NoBom.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            return Invalid(resolvedPath, byteLength, sha256, hasBom, null, null, 0, 0, [],
                "COLAB_NOTEBOOK_INVALID_ENCODING",
                $"Colab notebook at '{resolvedPath}' contains invalid UTF-8 byte sequences.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
        }
        catch (JsonException ex)
        {
            return Invalid(resolvedPath, byteLength, sha256, hasBom, null, null, 0, 0, [],
                "COLAB_NOTEBOOK_INVALID_JSON",
                $"Colab notebook at '{resolvedPath}' is not valid JSON: {ex.Message}");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, null, null, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook root JSON value must be an object.");
            }

            if (!root.TryGetProperty("nbformat", out var nbFormatEl) ||
                nbFormatEl.ValueKind != JsonValueKind.Number ||
                !nbFormatEl.TryGetInt32(out var nbFormat) ||
                nbFormat != 4)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, null, null, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook must specify integer 'nbformat' version 4.");
            }

            int? nbFormatMinor = null;
            if (!root.TryGetProperty("nbformat_minor", out var nbMinorEl) ||
                nbMinorEl.ValueKind != JsonValueKind.Number ||
                !nbMinorEl.TryGetInt32(out var parsedMinor) ||
                parsedMinor < 0)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, null, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook must specify a non-negative integer 'nbformat_minor'.");
            }

            nbFormatMinor = parsedMinor;

            if (!root.TryGetProperty("metadata", out var metadataEl) || metadataEl.ValueKind != JsonValueKind.Object)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook must contain a valid 'metadata' JSON object.");
            }

            if (!root.TryGetProperty("cells", out var cellsEl) || cellsEl.ValueKind != JsonValueKind.Array)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook JSON is missing a valid 'cells' array.");
            }

            var cellCount = cellsEl.GetArrayLength();
            if (cellCount == 0)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, 0, 0, [],
                    "COLAB_NOTEBOOK_INVALID_SCHEMA",
                    "Colab notebook 'cells' array must not be empty.");
            }

            var allIds = new HashSet<string>(StringComparer.Ordinal);
            var codeCellIds = new List<string>();
            var codeCellSourceById = new Dictionary<string, string>(StringComparer.Ordinal);

            var index = 0;
            foreach (var cell in cellsEl.EnumerateArray())
            {
                if (cell.ValueKind != JsonValueKind.Object)
                {
                    return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                        "COLAB_NOTEBOOK_INVALID_SCHEMA",
                        $"Notebook cell at index {index} is not a JSON object.");
                }

                if (!cell.TryGetProperty("cell_type", out var cellTypeEl) ||
                    cellTypeEl.ValueKind != JsonValueKind.String ||
                    !AllowedCellTypes.Contains(cellTypeEl.GetString() ?? string.Empty))
                {
                    return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                        "COLAB_NOTEBOOK_INVALID_SCHEMA",
                        $"Notebook cell at index {index} has an invalid or missing 'cell_type'.");
                }

                var cellType = cellTypeEl.GetString()!;

                if (!cell.TryGetProperty("id", out var idEl) ||
                    idEl.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(idEl.GetString()))
                {
                    return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                        "COLAB_NOTEBOOK_INVALID_SCHEMA",
                        $"Notebook cell at index {index} is missing a non-empty string 'id'.");
                }

                var cellId = idEl.GetString()!;
                if (!allIds.Add(cellId))
                {
                    return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                        "COLAB_NOTEBOOK_DUPLICATE_CELL_ID",
                        $"Notebook contains duplicate cell identifier '{cellId}' at index {index}.");
                }

                if (!cell.TryGetProperty("source", out var sourceEl) || !TryReadCellSource(sourceEl, out var sourceText))
                {
                    return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                        "COLAB_NOTEBOOK_INVALID_SCHEMA",
                        $"Notebook cell '{cellId}' (index {index}) has an invalid 'source' field (expected string or string array).");
                }

                if (string.Equals(cellType, "code", StringComparison.Ordinal))
                {
                    codeCellIds.Add(cellId);
                    codeCellSourceById[cellId] = sourceText;
                }

                index++;
            }

            var missingRequired = requiredCellIds.Where(id => !codeCellSourceById.ContainsKey(id)).ToArray();
            if (missingRequired.Length > 0)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                    "COLAB_NOTEBOOK_MISSING_CELLS",
                    $"Colab notebook is missing required code cell IDs: {string.Join(", ", missingRequired)}.");
            }

            var emptyRequired = requiredCellIds.Where(id => string.IsNullOrWhiteSpace(codeCellSourceById[id])).ToArray();
            if (emptyRequired.Length > 0)
            {
                return Invalid(resolvedPath, byteLength, sha256, hasBom, nbFormat, nbFormatMinor, cellCount, codeCellIds.Count, codeCellIds,
                    "COLAB_NOTEBOOK_EMPTY_REQUIRED_CELL",
                    $"Colab notebook has empty source in required code cell(s): {string.Join(", ", emptyRequired)}.");
            }

            return new ColabNotebookValidationResult(
                IsValid: true,
                ResolvedPath: resolvedPath,
                ByteLength: byteLength,
                Sha256: sha256,
                HasUtf8Bom: hasBom,
                NbFormat: nbFormat,
                NbFormatMinor: nbFormatMinor,
                CellCount: cellCount,
                CodeCellCount: codeCellIds.Count,
                CodeCellIds: codeCellIds);
        }
    }

    /// <summary>
    /// Creates an immutable temporary execution copy of the notebook excluding <paramref name="excludedCellId"/>,
    /// writes it as strict UTF-8 WITHOUT BOM, and re-validates the exact written bytes from disk before returning.
    /// </summary>
    internal static ColabExecutionNotebookArtifact CreateExecutionArtifact(
        string sourceNotebookPath,
        string excludedCellId,
        IReadOnlyList<string> requiredCellIds)
    {
        var sourceValidation = ValidateFile(sourceNotebookPath, requiredCellIds, rejectUtf8Bom: true);
        if (!sourceValidation.IsValid)
        {
            throw new InvalidOperationException(sourceValidation.ErrorMessage ?? "Source Colab notebook failed validation.");
        }

        var sourceBytes = File.ReadAllBytes(sourceNotebookPath);
        var sourceText = Utf8NoBom.GetString(sourceBytes);
        var root = JsonNode.Parse(sourceText)?.AsObject()
            ?? throw new InvalidOperationException("Colab notebook root is not a JSON object.");

        var remainingCellCount = 0;
        if (root["cells"] is JsonArray cells)
        {
            for (var i = cells.Count - 1; i >= 0; i--)
            {
                var cellId = cells[i]?["id"]?.GetValue<string>();
                if (string.Equals(cellId, excludedCellId, StringComparison.Ordinal))
                {
                    cells.RemoveAt(i);
                }
            }

            remainingCellCount = cells.Count;
        }

        var serialized = root.ToJsonString();
        var execBytes = Utf8NoBom.GetBytes(serialized);

        var tempDir = Path.GetTempPath();
        var stem = $"automaui-colab-exec-{Guid.NewGuid():N}";
        var tempPath = Path.Combine(tempDir, $"{stem}.ipynb");
        var expectedOutputPath = Path.Combine(tempDir, $"{stem}_output.ipynb");

        // Write raw BOM-free UTF-8 bytes directly so Encoding.UTF8 preamble can never be emitted.
        File.WriteAllBytes(tempPath, execBytes);

        // Verify the exact bytes on disk before handing the file to google-colab-cli.
        var writtenValidation = ValidateFile(tempPath, requiredCellIds, rejectUtf8Bom: true);
        if (!writtenValidation.IsValid || writtenValidation.Sha256 is null)
        {
            try { File.Delete(tempPath); } catch (IOException) { }
            throw new InvalidOperationException(
                $"Generated Colab execution notebook failed integrity verification: {writtenValidation.ErrorMessage}");
        }

        return new ColabExecutionNotebookArtifact(
            ExecutionNotebookPath: tempPath,
            ExpectedOutputNotebookPath: expectedOutputPath,
            SourceNotebookPath: sourceValidation.ResolvedPath,
            SourceSha256: sourceValidation.Sha256!,
            SourceByteLength: sourceValidation.ByteLength,
            ExecutionSha256: writtenValidation.Sha256,
            ExecutionByteLength: writtenValidation.ByteLength,
            ExecutedCellCount: remainingCellCount);
    }

    /// <summary>
    /// Parses the <c>&lt;stem&gt;_output.ipynb</c> file generated by <c>google-colab-cli exec</c>
    /// to recover exact failing cell metadata, exception type/value, sanitized traceback, and structured markers.
    /// </summary>
    internal static ColabOutputNotebookDiagnostic? TryParseOutputNotebook(
        string? outputNotebookPath,
        IEnumerable<string> secretsToRedact,
        Func<string?, IEnumerable<string>, string> sanitizer)
    {
        if (string.IsNullOrWhiteSpace(outputNotebookPath) || !File.Exists(outputNotebookPath))
        {
            return null;
        }

        try
        {
            var rawBytes = File.ReadAllBytes(outputNotebookPath);
            var span = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF
                ? rawBytes.AsSpan(3)
                : rawBytes.AsSpan();
            var text = Encoding.UTF8.GetString(span);

            using var doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("cells", out var cellsEl) || cellsEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            int? failingCellIndex = null;
            string? failingCellId = null;
            string? exceptionType = null;
            string? exceptionValue = null;
            string? sanitizedTraceback = null;
            string? structuredErrorCode = null;
            string? readyEndpoint = null;
            string? readyModel = null;
            var executedCellIds = new List<string>();
            var streamBuffer = new StringBuilder();

            var index = 0;
            foreach (var cell in cellsEl.EnumerateArray())
            {
                var cellType = cell.TryGetProperty("cell_type", out var ctEl) && ctEl.ValueKind == JsonValueKind.String
                    ? ctEl.GetString()
                    : null;
                var cellId = cell.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()
                    : null;

                var hasExecutionCount = cell.TryGetProperty("execution_count", out var ecEl) && ecEl.ValueKind == JsonValueKind.Number;
                var hasOutputs = cell.TryGetProperty("outputs", out var outputsEl) &&
                                 outputsEl.ValueKind == JsonValueKind.Array &&
                                 outputsEl.GetArrayLength() > 0;

                if (string.Equals(cellType, "code", StringComparison.Ordinal) && (hasExecutionCount || hasOutputs) && !string.IsNullOrWhiteSpace(cellId))
                {
                    executedCellIds.Add(cellId);
                }

                if (hasOutputs)
                {
                    foreach (var output in outputsEl.EnumerateArray())
                    {
                        var outputType = output.TryGetProperty("output_type", out var otEl) && otEl.ValueKind == JsonValueKind.String
                            ? otEl.GetString()
                            : null;

                        if (string.Equals(outputType, "stream", StringComparison.Ordinal) &&
                            output.TryGetProperty("text", out var textEl) &&
                            TryReadCellSource(textEl, out var streamText))
                        {
                            var cleanStream = sanitizer(StripAnsi(streamText), secretsToRedact);
                            streamBuffer.AppendLine(cleanStream);

                            var errMatches = StructuredErrorRegex().Matches(cleanStream);
                            if (errMatches.Count > 0)
                            {
                                structuredErrorCode = errMatches[^1].Groups["codeId"].Value;
                            }

                            var readyMatches = ReadyMarkerRegex().Matches(cleanStream);
                            if (readyMatches.Count > 0)
                            {
                                readyEndpoint = readyMatches[^1].Groups["endpoint"].Value.TrimEnd('/');
                                readyModel = readyMatches[^1].Groups["model"].Success
                                    ? readyMatches[^1].Groups["model"].Value
                                    : null;
                            }
                        }
                        else if (string.Equals(outputType, "error", StringComparison.Ordinal) && failingCellIndex is null)
                        {
                            failingCellIndex = index;
                            failingCellId = cellId;
                            exceptionType = output.TryGetProperty("ename", out var enameEl) && enameEl.ValueKind == JsonValueKind.String
                                ? enameEl.GetString()
                                : null;

                            var rawEvalue = output.TryGetProperty("evalue", out var evalueEl) && evalueEl.ValueKind == JsonValueKind.String
                                ? evalueEl.GetString()
                                : null;
                            exceptionValue = string.IsNullOrWhiteSpace(rawEvalue)
                                ? null
                                : sanitizer(StripAnsi(rawEvalue), secretsToRedact);

                            if (output.TryGetProperty("traceback", out var tbEl) && TryReadCellSource(tbEl, out var tbRaw))
                            {
                                var cleanTb = sanitizer(StripAnsi(tbRaw), secretsToRedact);
                                sanitizedTraceback = cleanTb.Length <= 600 ? cleanTb : cleanTb[^600..];
                            }

                            if (exceptionValue is not null)
                            {
                                var errMatch = StructuredErrorRegex().Match(exceptionValue);
                                if (errMatch.Success)
                                {
                                    structuredErrorCode = errMatch.Groups["codeId"].Value;
                                }
                            }
                        }
                    }
                }

                index++;
            }

            var excerpt = streamBuffer.Length == 0 ? null : streamBuffer.ToString().Trim();
            if (excerpt is not null && excerpt.Length > 700)
            {
                excerpt = excerpt[^700..];
            }

            return new ColabOutputNotebookDiagnostic(
                FailingCellIndex: failingCellIndex,
                FailingCellId: failingCellId,
                ExceptionType: exceptionType,
                ExceptionValue: exceptionValue,
                SanitizedTraceback: sanitizedTraceback,
                StructuredErrorCode: structuredErrorCode,
                ReadyEndpoint: readyEndpoint,
                ReadyModel: readyModel,
                ExecutedCellIds: executedCellIds,
                SanitizedStreamExcerpt: excerpt);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts a verified <c>AUTOMAUI_READY endpoint=... model=...</c> marker from sanitized output text.
    /// </summary>
    internal static bool TryExtractReadyMarker(string? text, out string endpoint, out string? model)
    {
        endpoint = string.Empty;
        model = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var matches = ReadyMarkerRegex().Matches(text);
        if (matches.Count == 0)
        {
            return false;
        }

        var match = matches[^1];
        endpoint = match.Groups["endpoint"].Value.TrimEnd('/');
        model = match.Groups["model"].Success ? match.Groups["model"].Value : null;
        return Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
               string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extracts the last explicit <c>AUTOMAUI_ERR=CODE</c> marker from sanitized output text.
    /// </summary>
    internal static string? TryExtractStructuredErrorCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var matches = StructuredErrorRegex().Matches(text);
        return matches.Count > 0 ? matches[^1].Groups["codeId"].Value : null;
    }

    /// <summary>Computes the lowercase hexadecimal SHA-256 hash of a byte buffer.</summary>
    internal static string ComputeSha256Hex(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>Reads a Jupyter cell <c>source</c> or stream <c>text</c> property (string or array of strings).</summary>
    private static bool TryReadCellSource(JsonElement element, out string text)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            text = element.GetString() ?? string.Empty;
            return true;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    text = string.Empty;
                    return false;
                }

                sb.Append(item.GetString());
            }

            text = sb.ToString();
            return true;
        }

        text = string.Empty;
        return false;
    }

    /// <summary>Strips ANSI color escape codes from terminal/traceback strings.</summary>
    private static string StripAnsi(string text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : AnsiEscapeRegex().Replace(text, string.Empty);
    }

    /// <summary>Constructs a failed <see cref="ColabNotebookValidationResult"/>.</summary>
    private static ColabNotebookValidationResult Invalid(
        string resolvedPath,
        long byteLength,
        string sha256,
        bool hasBom,
        int? nbFormat,
        int? nbFormatMinor,
        int cellCount,
        int codeCellCount,
        IReadOnlyList<string> codeCellIds,
        string errorCode,
        string errorMessage)
    {
        return new ColabNotebookValidationResult(
            IsValid: false,
            ResolvedPath: resolvedPath,
            ByteLength: byteLength,
            Sha256: sha256,
            HasUtf8Bom: hasBom,
            NbFormat: nbFormat,
            NbFormatMinor: nbFormatMinor,
            CellCount: cellCount,
            CodeCellCount: codeCellCount,
            CodeCellIds: codeCellIds,
            ErrorCode: errorCode,
            ErrorMessage: errorMessage);
    }
}
