namespace AutoCore;

/// <summary>
/// Represents a parsed two-component numeric automation package format version (major.minor).
/// Format versions are compared numerically and deterministically, never lexicographically.
/// </summary>
public readonly record struct PackageFormatVersionNumber : IComparable<PackageFormatVersionNumber>, IComparable
{
    public int Major { get; }
    public int Minor { get; }

    public PackageFormatVersionNumber(int major, int minor)
    {
        if (major < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(major), "Major version component cannot be negative.");
        }

        if (minor < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minor), "Minor version component cannot be negative.");
        }

        Major = major;
        Minor = minor;
    }

    /// <summary>
    /// Attempts to parse a format version string formatted strictly as '&lt;major&gt;.&lt;minor&gt;'.
    /// Redundant leading zeros (e.g. '01.0') and negative numbers are rejected.
    /// </summary>
    public static bool TryParse(string? versionText, out PackageFormatVersionNumber result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(versionText))
        {
            return false;
        }

        string trimmed = versionText.Trim();
        var parts = trimmed.Split('.');
        if (parts.Length != 2)
        {
            return false;
        }

        string majorStr = parts[0];
        string minorStr = parts[1];

        if (string.IsNullOrWhiteSpace(majorStr) || string.IsNullOrWhiteSpace(minorStr))
        {
            return false;
        }

        // Prevent redundant leading zeros, e.g. "01.0" or "0.01", while permitting "0.0", "0.1", "10.0"
        if (majorStr.Length > 1 && majorStr.StartsWith('0'))
        {
            return false;
        }

        if (minorStr.Length > 1 && minorStr.StartsWith('0'))
        {
            return false;
        }

        if (!int.TryParse(majorStr, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int major) ||
            !int.TryParse(minorStr, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int minor))
        {
            return false;
        }

        if (major < 0 || minor < 0)
        {
            return false;
        }

        result = new PackageFormatVersionNumber(major, minor);
        return true;
    }

    /// <summary>
    /// Parses a format version string formatted as '&lt;major&gt;.&lt;minor&gt;', throwing <see cref="FormatException"/> if invalid.
    /// </summary>
    public static PackageFormatVersionNumber Parse(string versionText)
    {
        if (!TryParse(versionText, out var result))
        {
            throw new FormatException($"String '{versionText}' is not a valid package format version. Expected format is '<major>.<minor>' with non-negative integers.");
        }

        return result;
    }

    public int CompareTo(PackageFormatVersionNumber other)
    {
        int majorComparison = Major.CompareTo(other.Major);
        return majorComparison != 0 ? majorComparison : Minor.CompareTo(other.Minor);
    }

    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is PackageFormatVersionNumber other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(PackageFormatVersionNumber)}.", nameof(obj));
    }

    public static bool operator <(PackageFormatVersionNumber left, PackageFormatVersionNumber right) => left.CompareTo(right) < 0;
    public static bool operator <=(PackageFormatVersionNumber left, PackageFormatVersionNumber right) => left.CompareTo(right) <= 0;
    public static bool operator >(PackageFormatVersionNumber left, PackageFormatVersionNumber right) => left.CompareTo(right) > 0;
    public static bool operator >=(PackageFormatVersionNumber left, PackageFormatVersionNumber right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Major}.{Minor}";
}

