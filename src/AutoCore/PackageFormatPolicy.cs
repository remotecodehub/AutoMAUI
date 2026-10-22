namespace AutoCore;

/// <summary>
/// Implements deterministic classification and compatibility evaluation for automation package format versions.
/// Supports both runner consumption checks and producer/consumer compatibility negotiation.
/// </summary>
public static class PackageFormatPolicy
{
    /// <summary>
    /// Evaluates the compatibility of a declared format version string against a set of supported consumer versions.
    /// </summary>
    /// <param name="declaredVersion">The format version declared in index.json.</param>
    /// <param name="supportedVersions">Supported versions recognized by the consumer. If null, defaults to <see cref="PackageFormatVersion.SupportedVersions"/>.</param>
    /// <param name="migrators">Optional migrators available to transform older versions.</param>
    /// <param name="path">Optional path for diagnostic reporting (e.g. 'index.json').</param>
    public static PackageFormatCompatibilityResult CheckCompatibility(
        string? declaredVersion,
        IEnumerable<string>? supportedVersions = null,
        IEnumerable<IPackageFormatMigrator>? migrators = null,
        string? path = null)
    {
        var supportedSet = supportedVersions != null
            ? new HashSet<string>(supportedVersions, StringComparer.Ordinal)
            : PackageFormatVersion.SupportedVersions;

        string supportedListStr = string.Join(", ", supportedSet.OrderBy(v => v, StringComparer.Ordinal));

        // 1. Missing or blank version
        if (string.IsNullOrWhiteSpace(declaredVersion))
        {
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.InvalidOrUnknown,
                DeclaredVersion = declaredVersion,
                IsCompatible = false,
                Message = "Root manifest 'index.json' is missing required property 'formatVersion' or it is empty.",
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.MissingFormatVersion,
                    "Root manifest 'index.json' is missing required property 'formatVersion' or it is empty.",
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        string trimmed = declaredVersion.Trim();

        // 2. Syntax check
        if (!PackageFormatVersionNumber.TryParse(trimmed, out var parsedVersion))
        {
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.InvalidOrUnknown,
                DeclaredVersion = declaredVersion,
                IsCompatible = false,
                Message = $"Automation package formatVersion '{declaredVersion}' is malformed or invalid. Expected format is '<major>.<minor>' with non-negative integers.",
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.InvalidFormatVersion,
                    $"Automation package formatVersion '{declaredVersion}' is malformed or invalid. Expected format is '<major>.<minor>' with non-negative integers.",
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        // 3. Supported check
        if (supportedSet.Contains(trimmed))
        {
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.Supported,
                DeclaredVersion = declaredVersion,
                ParsedVersion = parsedVersion,
                IsCompatible = true,
                Message = $"Automation package formatVersion '{declaredVersion}' is supported."
            };
        }

        // 4. Numerical range comparison against supported versions
        var parsedSupported = supportedSet
            .Select(v => PackageFormatVersionNumber.TryParse(v, out var pv) ? (Valid: true, Version: pv) : (Valid: false, Version: default))
            .Where(t => t.Valid)
            .Select(t => t.Version)
            .OrderBy(v => v)
            .ToList();

        if (parsedSupported.Count == 0)
        {
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.InvalidOrUnknown,
                DeclaredVersion = declaredVersion,
                ParsedVersion = parsedVersion,
                IsCompatible = false,
                Message = "Consumer does not have any supported format versions configured.",
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.UnsupportedFormatVersion,
                    "Consumer does not have any supported format versions configured.",
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        var minSupported = parsedSupported[0];

        if (parsedVersion < minSupported)
        {
            // Preceding format version (older)
            // Check for explicit migration
            var applicableMigrator = migrators?.FirstOrDefault(m => m.CanMigrate(trimmed, PackageFormatVersion.Current));
            if (applicableMigrator != null)
            {
                return new PackageFormatCompatibilityResult
                {
                    Status = PackageFormatCompatibilityStatus.UnsupportedOlder,
                    DeclaredVersion = declaredVersion,
                    ParsedVersion = parsedVersion,
                    IsCompatible = false,
                    CanMigrate = true,
                    MigrationTargetVersion = applicableMigrator.TargetVersion,
                    Message = $"Automation package formatVersion '{declaredVersion}' is a previous format version with an available migration to '{applicableMigrator.TargetVersion}'.",
                    Diagnostic = new PackageDiagnostic(
                        DiagnosticCodes.UnsupportedOlderFormatVersion,
                        $"Automation package formatVersion '{declaredVersion}' is a previous format version with an available migration to '{applicableMigrator.TargetVersion}'.",
                        DiagnosticSeverity.Error,
                        path)
                };
            }

            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.UnsupportedOlder,
                DeclaredVersion = declaredVersion,
                ParsedVersion = parsedVersion,
                IsCompatible = false,
                CanMigrate = false,
                Message = $"Automation package formatVersion '{declaredVersion}' is a previous format version that is not supported and has no migration available. Supported versions: {supportedListStr}.",
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.UnsupportedOlderFormatVersion,
                    $"Automation package formatVersion '{declaredVersion}' is a previous format version that is not supported and has no migration available. Supported versions: {supportedListStr}.",
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        // Future version exceeding supported range (or intermediate gap if any)
        // Note: future versions can never be migrated backward!
        return new PackageFormatCompatibilityResult
        {
            Status = PackageFormatCompatibilityStatus.UnsupportedFuture,
            DeclaredVersion = declaredVersion,
            ParsedVersion = parsedVersion,
            IsCompatible = false,
            CanMigrate = false,
            Message = $"Automation package formatVersion '{declaredVersion}' is not supported. Supported versions: {supportedListStr}.",
            Diagnostic = new PackageDiagnostic(
                DiagnosticCodes.UnsupportedFormatVersion,
                $"Automation package formatVersion '{declaredVersion}' is not supported. Supported versions: {supportedListStr}.",
                DiagnosticSeverity.Error,
                path)
        };
    }

    /// <summary>
    /// Evaluates compatibility between a producer (editor) outputting a given format version
    /// and a consumer (runner) with given supported capabilities.
    /// </summary>
    public static PackageFormatCompatibilityResult EvaluateProducerConsumer(
        string? producerVersion,
        IEnumerable<string>? consumerSupportedVersions = null,
        IEnumerable<IPackageFormatMigrator>? migrators = null) =>
        CheckCompatibility(producerVersion, consumerSupportedVersions, migrators);
}

