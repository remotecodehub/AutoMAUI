namespace AutoCore;

/// <summary>
/// Stable diagnostic error and warning codes for automation package operations.
/// </summary>
public static class DiagnosticCodes
{
    // Archive structure
    public const string ArchiveNotFound = "PKG001";
    public const string ArchiveUnreadable = "PKG002";
    public const string ArchiveEmpty = "PKG003";

    // Manifest structure and format versioning
    public const string MissingIndexJson = "PKG010";
    public const string InvalidIndexJson = "PKG011";
    public const string InvalidIndexJsonShape = "PKG012";
    public const string MissingFormatVersion = "PKG013";
    public const string UnsupportedFormatVersion = "PKG014";
    public const string UnsupportedFutureFormatVersion = UnsupportedFormatVersion;
    public const string InvalidFormatVersion = "PKG015";
    public const string UnsupportedOlderFormatVersion = "PKG016";
    public const string UnsupportedIntermediateFormatVersion = "PKG017";
    public const string InvalidFormatVersionConfiguration = "PKG018";

    // Path safety and normalization
    public const string UnsafePathAbsolute = "PKG020";
    public const string UnsafePathTraversal = "PKG021";
    public const string UnsafePathDriveQualified = "PKG022";
    public const string UnsafePathUnc = "PKG023";
    public const string UnsafePathInvalidSegment = "PKG024";
    public const string DuplicateEntryPath = "PKG025";
    public const string FileDirectoryConflict = "PKG026";

    // Resource safety limits
    public const string MaxEntryCountExceeded = "PKG030";
    public const string MaxTotalUncompressedSizeExceeded = "PKG031";
    public const string MaxSingleFileSizeExceeded = "PKG032";
    public const string MaxDecompressionRatioExceeded = "PKG033";

    // Extraction safety
    public const string ExtractionDestinationEscaped = "PKG040";
    public const string ExtractionConflict = "PKG041";
    public const string ExtractionFailed = "PKG042";
}

