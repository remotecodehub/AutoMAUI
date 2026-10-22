using System.Text.RegularExpressions;

namespace AutoSerialization;

/// <summary>
/// Validates package identifiers and version/range constraints for service package dependencies.
/// </summary>
public static partial class PackageVersionRangeHelper
{
    private static readonly Regex PackageIdRegex = new(
        @"^[A-Za-z0-9_]+([A-Za-z0-9_.-]*[A-Za-z0-9_]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex VersionPartRegex = new(
        @"^[0-9]+(?:\.[0-9]+){0,3}(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FloatingVersionRegex = new(
        @"^[0-9]+(?:\.[0-9]+)*(?:\.\*)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OperatorVersionRegex = new(
        @"^(>=|>|<=|<|\^|~)\s*([0-9]+(?:\.[0-9]+){0,3}(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Validates whether a package ID satisfies standard NuGet/service package naming rules.
    /// </summary>
    public static bool IsValidPackageId(string? packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId)) return false;
        if (packageId.Length > 128) return false;
        if (packageId.Contains("..", StringComparison.Ordinal)) return false;

        return PackageIdRegex.IsMatch(packageId);
    }

    /// <summary>
    /// Validates whether a version string represents a valid single version (e.g. "1.0.0", "2.1.0-preview.1").
    /// </summary>
    public static bool IsValidSingleVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        return VersionPartRegex.IsMatch(version.Trim());
    }

    /// <summary>
    /// Validates whether a version string represents a valid version, prefix operator, floating version, or bracket range.
    /// </summary>
    public static bool IsValidVersionOrRange(string? versionOrRange, out string? errorMessage)
    {
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(versionOrRange))
        {
            errorMessage = "Version or version constraint cannot be empty.";
            return false;
        }

        string trimmed = versionOrRange.Trim();

        // 1. Single exact version: e.g. "1.0.0", "0.1.0-beta.1"
        if (VersionPartRegex.IsMatch(trimmed))
        {
            return true;
        }

        // 2. Floating version: e.g. "1.*", "1.0.*"
        if (FloatingVersionRegex.IsMatch(trimmed) && trimmed.EndsWith('*'))
        {
            return true;
        }

        // 3. Operator notation: e.g. ">= 1.0.0", "^1.2.0", "~2.0"
        if (OperatorVersionRegex.IsMatch(trimmed))
        {
            return true;
        }

        // 4. Bracket range notation: e.g. "[1.0.0, 2.0.0)", "[1.0.0]", "[1.0.0, )"
        if ((trimmed.StartsWith('[') || trimmed.StartsWith('(')) &&
            (trimmed.EndsWith(']') || trimmed.EndsWith(')')))
        {
            return ValidateIntervalRange(trimmed, out errorMessage);
        }

        errorMessage = $"Version constraint '{versionOrRange}' is not a recognized version or range format.";
        return false;
    }

    private static bool ValidateIntervalRange(string range, out string? errorMessage)
    {
        errorMessage = null;
        char open = range[0];
        char close = range[^1];
        string inner = range[1..^1].Trim();

        if (string.IsNullOrWhiteSpace(inner))
        {
            errorMessage = "Interval range cannot be empty.";
            return false;
        }

        int commaIndex = inner.IndexOf(',');
        if (commaIndex < 0)
        {
            // Exact single version in bracket syntax: e.g. "[1.0.0]"
            if (open == '[' && close == ']')
            {
                if (IsValidSingleVersion(inner))
                {
                    return true;
                }
                errorMessage = $"Single version '{inner}' inside brackets is not a valid version.";
                return false;
            }

            errorMessage = "Single-bound range without comma must use closed brackets '[version]'.";
            return false;
        }

        string minStr = inner[..commaIndex].Trim();
        string maxStr = inner[(commaIndex + 1)..].Trim();

        if (string.IsNullOrEmpty(minStr) && string.IsNullOrEmpty(maxStr))
        {
            errorMessage = "Interval range must specify at least a lower or upper bound.";
            return false;
        }

        Version? parsedMin = null;
        Version? parsedMax = null;

        if (!string.IsNullOrEmpty(minStr))
        {
            if (!IsValidSingleVersion(minStr))
            {
                errorMessage = $"Lower bound '{minStr}' is not a valid version.";
                return false;
            }
            parsedMin = TryNormalizeToSystemVersion(minStr);
        }

        if (!string.IsNullOrEmpty(maxStr))
        {
            if (!IsValidSingleVersion(maxStr))
            {
                errorMessage = $"Upper bound '{maxStr}' is not a valid version.";
                return false;
            }
            parsedMax = TryNormalizeToSystemVersion(maxStr);
        }

        // Compare min and max if both are numeric
        if (parsedMin != null && parsedMax != null)
        {
            if (parsedMin > parsedMax)
            {
                errorMessage = $"Range lower bound '{minStr}' cannot be greater than upper bound '{maxStr}'.";
                return false;
            }

            if (parsedMin == parsedMax && (open != '[' || close != ']'))
            {
                errorMessage = $"Range with identical bounds '{minStr}' must be inclusive on both ends ('[...]').";
                return false;
            }
        }

        return true;
    }

    private static Version? TryNormalizeToSystemVersion(string v)
    {
        // Strip prerelease and build metadata for basic numeric comparison
        int metaIdx = v.IndexOfAny(['-', '+']);
        string numericPart = metaIdx >= 0 ? v[..metaIdx] : v;

        var parts = numericPart.Split('.');
        if (parts.Length == 1 && int.TryParse(parts[0], out int maj))
        {
            return new Version(maj, 0, 0);
        }
        if (parts.Length == 2 && int.TryParse(parts[0], out maj) && int.TryParse(parts[1], out int min))
        {
            return new Version(maj, min, 0);
        }
        if (Version.TryParse(numericPart, out var res))
        {
            return res;
        }
        return null;
    }
}
