using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Provides path normalization and safety validation for archive entry paths.
/// Ensures all entry paths are safe, relative, portable, and free of traversal or escape vulnerabilities.
/// </summary>
public static partial class PackagePathHelper
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    /// <summary>
    /// Validates and normalizes an archive entry path.
    /// Returns true if the path is safe and valid; otherwise false, returning specific diagnostics.
    /// </summary>
    /// <param name="rawPath">The entry path from the archive or file system.</param>
    /// <param name="normalizedPath">The normalized relative path using forward slashes (null if invalid).</param>
    /// <param name="diagnostics">List of diagnostics explaining any safety or structural violations.</param>
    /// <returns>True if path is valid; false otherwise.</returns>
    public static bool ValidateAndNormalizePath(
        string? rawPath,
        out string? normalizedPath,
        out List<PackageDiagnostic> diagnostics)
    {
        diagnostics = new List<PackageDiagnostic>();
        normalizedPath = null;

        if (string.IsNullOrWhiteSpace(rawPath))
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathInvalidSegment,
                "Archive entry path cannot be null, empty, or whitespace.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        // Check for null characters
        if (rawPath.Contains('\0'))
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathInvalidSegment,
                "Archive entry path contains prohibited null character.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        // Check for UNC path (starts with // or \\)
        if (rawPath.StartsWith("//", StringComparison.Ordinal) || rawPath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathUnc,
                $"Archive entry path '{rawPath}' is an unsafe UNC network path.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        // Check for Windows drive qualification (e.g., C:foo or C:\foo)
        if (rawPath.Length >= 2 && char.IsAsciiLetter(rawPath[0]) && rawPath[1] == ':')
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathDriveQualified,
                $"Archive entry path '{rawPath}' is an unsafe Windows drive-qualified path.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        // Check for absolute path (starts with / or \)
        if (rawPath.StartsWith('/') || rawPath.StartsWith('\\'))
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathAbsolute,
                $"Archive entry path '{rawPath}' is an unsafe absolute path.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        // Split into segments by / and \
        var rawSegments = rawPath.Split(new[] { '/', '\\' });
        var cleanSegments = new List<string>(rawSegments.Length);

        for (int i = 0; i < rawSegments.Length; i++)
        {
            var segment = rawSegments[i];

            // Trailing empty segment in directory entries (e.g. "automation/") is permissible if it's the last segment
            if (string.IsNullOrEmpty(segment))
            {
                if (i == rawSegments.Length - 1 && cleanSegments.Count > 0)
                {
                    // This indicates an explicit directory entry
                    continue;
                }

                diagnostics.Add(new PackageDiagnostic(
                    DiagnosticCodes.UnsafePathInvalidSegment,
                    $"Archive entry path '{rawPath}' contains empty segment or consecutive slashes.",
                    DiagnosticSeverity.Error,
                    rawPath));
                return false;
            }

            // Traversal parent segment (..)
            if (segment == "..")
            {
                diagnostics.Add(new PackageDiagnostic(
                    DiagnosticCodes.UnsafePathTraversal,
                    $"Archive entry path '{rawPath}' contains prohibited directory traversal segment ('..').",
                    DiagnosticSeverity.Error,
                    rawPath));
                return false;
            }

            // Current directory segment (.)
            if (segment == ".")
            {
                diagnostics.Add(new PackageDiagnostic(
                    DiagnosticCodes.UnsafePathInvalidSegment,
                    $"Archive entry path '{rawPath}' contains prohibited self-reference segment ('.').",
                    DiagnosticSeverity.Error,
                    rawPath));
                return false;
            }

            // Check invalid characters in segment
            if (segment.IndexOfAny(InvalidFileNameChars) >= 0)
            {
                diagnostics.Add(new PackageDiagnostic(
                    DiagnosticCodes.UnsafePathInvalidSegment,
                    $"Archive entry path '{rawPath}' contains invalid file or directory characters in segment '{segment}'.",
                    DiagnosticSeverity.Error,
                    rawPath));
                return false;
            }

            cleanSegments.Add(segment);
        }

        if (cleanSegments.Count == 0)
        {
            diagnostics.Add(new PackageDiagnostic(
                DiagnosticCodes.UnsafePathInvalidSegment,
                $"Archive entry path '{rawPath}' contains no valid path segments.",
                DiagnosticSeverity.Error,
                rawPath));
            return false;
        }

        normalizedPath = string.Join('/', cleanSegments);
        return true;
    }

    /// <summary>
    /// Checks if a path is considered a directory entry in a ZIP archive (ends with / or \).
    /// </summary>
    public static bool IsDirectoryEntry(string rawPath)
    {
        if (string.IsNullOrEmpty(rawPath)) return false;
        return rawPath.EndsWith('/') || rawPath.EndsWith('\\');
    }
}

