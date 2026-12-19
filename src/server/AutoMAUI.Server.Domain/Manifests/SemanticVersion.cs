using System.Globalization;
using System.Text.RegularExpressions;

namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents a strict Semantic Versioning 2.0.0 version value with deterministic precedence comparison.
/// </summary>
public readonly partial record struct SemanticVersion : IComparable<SemanticVersion>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticVersion"/> struct.
    /// </summary>
    /// <param name="major">The major version component.</param>
    /// <param name="minor">The minor version component.</param>
    /// <param name="patch">The patch version component.</param>
    /// <param name="preRelease">The optional pre-release label without leading hyphen.</param>
    /// <param name="buildMetadata">The optional build metadata label without leading plus sign.</param>
    /// <param name="raw">The original canonical SemVer 2.0.0 string.</param>
    private SemanticVersion(
        int major,
        int minor,
        int patch,
        string? preRelease,
        string? buildMetadata,
        string raw)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = preRelease;
        BuildMetadata = buildMetadata;
        Raw = raw;
    }

    /// <summary>
    /// Gets the major version number.
    /// </summary>
    public int Major { get; }

    /// <summary>
    /// Gets the minor version number.
    /// </summary>
    public int Minor { get; }

    /// <summary>
    /// Gets the patch version number.
    /// </summary>
    public int Patch { get; }

    /// <summary>
    /// Gets the optional pre-release label.
    /// </summary>
    public string? PreRelease { get; }

    /// <summary>
    /// Gets the optional build metadata label.
    /// </summary>
    public string? BuildMetadata { get; }

    /// <summary>
    /// Gets the original canonical version string.
    /// </summary>
    public string Raw { get; }

    /// <summary>
    /// Gets a value indicating whether this version is a pre-release version.
    /// </summary>
    public bool IsPreRelease => !string.IsNullOrEmpty(PreRelease);

    /// <summary>
    /// Attempts to parse a strict SemVer 2.0.0 string.
    /// </summary>
    /// <param name="value">The candidate version string.</param>
    /// <param name="version">When this method returns, contains the parsed version if valid.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string? value, out SemanticVersion version)
    {
        version = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 64)
        {
            return false;
        }

        var match = SemVerRegex().Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups["major"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(match.Groups["minor"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(match.Groups["patch"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            return false;
        }

        var preRelease = match.Groups["prerelease"].Success ? match.Groups["prerelease"].Value : null;
        var build = match.Groups["build"].Success ? match.Groups["build"].Value : null;

        if (preRelease is not null && !ValidatePreReleaseIdentifiers(preRelease))
        {
            return false;
        }

        if (build is not null && !ValidateBuildIdentifiers(build))
        {
            return false;
        }

        version = new SemanticVersion(major, minor, patch, preRelease, build, trimmed);
        return true;
    }

    /// <summary>
    /// Parses a strict SemVer 2.0.0 string or throws <see cref="ManifestDomainException"/>.
    /// </summary>
    /// <param name="value">The version string to parse.</param>
    /// <returns>The parsed <see cref="SemanticVersion"/>.</returns>
    public static SemanticVersion Parse(string value)
    {
        if (!TryParse(value, out var version))
        {
            throw new ManifestDomainException($"'{value}' is not a valid SemVer 2.0.0 version.");
        }

        return version;
    }

    /// <summary>
    /// Compares this instance to another <see cref="SemanticVersion"/> using SemVer 2.0.0 precedence rules.
    /// Build metadata is ignored in precedence comparisons.
    /// </summary>
    /// <param name="other">The other semantic version.</param>
    /// <returns>A negative value if less than <paramref name="other"/>, zero if equal in precedence, or positive if greater.</returns>
    public int CompareTo(SemanticVersion other)
    {
        var majorCompare = Major.CompareTo(other.Major);
        if (majorCompare != 0)
        {
            return majorCompare;
        }

        var minorCompare = Minor.CompareTo(other.Minor);
        if (minorCompare != 0)
        {
            return minorCompare;
        }

        var patchCompare = Patch.CompareTo(other.Patch);
        if (patchCompare != 0)
        {
            return patchCompare;
        }

        if (string.IsNullOrEmpty(PreRelease) && string.IsNullOrEmpty(other.PreRelease))
        {
            return 0;
        }

        if (string.IsNullOrEmpty(PreRelease))
        {
            return 1;
        }

        if (string.IsNullOrEmpty(other.PreRelease))
        {
            return -1;
        }

        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    /// <summary>
    /// Returns the canonical version string.
    /// </summary>
    /// <returns>The canonical version string.</returns>
    public override string ToString() => Raw ?? $"{Major}.{Minor}.{Patch}";

    /// <summary>
    /// Determines whether the left version has strictly greater precedence than the right version.
    /// </summary>
    /// <param name="left">The left version.</param>
    /// <param name="right">The right version.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is greater than <paramref name="right"/>.</returns>
    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Determines whether the left version has strictly lower precedence than the right version.
    /// </summary>
    /// <param name="left">The left version.</param>
    /// <param name="right">The right version.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is less than <paramref name="right"/>.</returns>
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Determines whether the left version has greater or equal precedence than the right version.
    /// </summary>
    /// <param name="left">The left version.</param>
    /// <param name="right">The right version.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</returns>
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Determines whether the left version has lower or equal precedence than the right version.
    /// </summary>
    /// <param name="left">The left version.</param>
    /// <param name="right">The right version.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> is less than or equal to <paramref name="right"/>.</returns>
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    /// <summary>
    /// Validates dot-separated pre-release identifiers according to SemVer 2.0.0 rules (no empty parts or numeric leading zeros).
    /// </summary>
    /// <param name="preRelease">The pre-release section.</param>
    /// <returns><see langword="true"/> when all identifiers are valid.</returns>
    private static bool ValidatePreReleaseIdentifiers(string preRelease)
    {
        var parts = preRelease.Split('.');
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                return false;
            }

            if (IsAllDigits(part) && part.Length > 1 && part[0] == '0')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Validates dot-separated build metadata identifiers according to SemVer 2.0.0 rules.
    /// </summary>
    /// <param name="build">The build metadata section.</param>
    /// <returns><see langword="true"/> when all identifiers are non-empty.</returns>
    private static bool ValidateBuildIdentifiers(string build)
    {
        var parts = build.Split('.');
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Compares two SemVer 2.0.0 pre-release labels.
    /// </summary>
    /// <param name="left">The left pre-release string.</param>
    /// <param name="right">The right pre-release string.</param>
    /// <returns>Comparison result according to SemVer 2.0.0 section 11.</returns>
    private static int ComparePreRelease(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var minLength = Math.Min(leftParts.Length, rightParts.Length);

        for (var i = 0; i < minLength; i++)
        {
            var leftIsNum = IsAllDigits(leftParts[i]);
            var rightIsNum = IsAllDigits(rightParts[i]);

            if (leftIsNum && rightIsNum)
            {
                var numCompare = CompareNumericStrings(leftParts[i], rightParts[i]);
                if (numCompare != 0)
                {
                    return numCompare;
                }
            }
            else if (leftIsNum != rightIsNum)
            {
                return leftIsNum ? -1 : 1;
            }
            else
            {
                var strCompare = string.CompareOrdinal(leftParts[i], rightParts[i]);
                if (strCompare != 0)
                {
                    return strCompare;
                }
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    /// <summary>
    /// Determines whether every character in a string is an ASCII digit.
    /// </summary>
    /// <param name="value">The string to inspect.</param>
    /// <returns><see langword="true"/> if all characters are ASCII digits.</returns>
    private static bool IsAllDigits(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] < '0' || value[i] > '9')
            {
                return false;
            }
        }

        return value.Length > 0;
    }

    /// <summary>
    /// Compares two non-negative integer strings without overflow.
    /// </summary>
    /// <param name="left">The left numeric string.</param>
    /// <param name="right">The right numeric string.</param>
    /// <returns>Standard comparison sign.</returns>
    private static int CompareNumericStrings(string left, string right)
    {
        var lengthCompare = left.Length.CompareTo(right.Length);
        return lengthCompare != 0 ? lengthCompare : string.CompareOrdinal(left, right);
    }

    /// <summary>
    /// Compiled strict SemVer 2.0.0 regular expression.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"^(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)(?:-(?<prerelease>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+(?<build>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex SemVerRegex();
}
