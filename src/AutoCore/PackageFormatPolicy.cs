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
        // 1. Validate supportedVersions configuration
        var rawSupportedList = supportedVersions != null
            ? supportedVersions.ToList()
            : PackageFormatVersion.SupportedVersions.ToList();

        if (rawSupportedList.Count == 0)
        {
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.InvalidConfiguration,
                DeclaredVersion = declaredVersion,
                IsCompatible = false,
                Message = "Supported versions configuration cannot be empty.",
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.InvalidFormatVersionConfiguration,
                    "Supported versions configuration cannot be empty.",
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        var parsedSupportedList = new List<PackageFormatVersionNumber>();
        var invalidConfigEntries = new List<string>();

        foreach (var entry in rawSupportedList)
        {
            if (string.IsNullOrWhiteSpace(entry) || !PackageFormatVersionNumber.TryParse(entry, out var parsed))
            {
                invalidConfigEntries.Add(entry ?? "<null>");
            }
            else
            {
                parsedSupportedList.Add(parsed);
            }
        }

        if (invalidConfigEntries.Count > 0)
        {
            string invalidListStr = string.Join(", ", invalidConfigEntries.Select(e => $"'{e}'"));
            string message = $"Supported versions configuration contains invalid version string(s): {invalidListStr}.";
            return new PackageFormatCompatibilityResult
            {
                Status = PackageFormatCompatibilityStatus.InvalidConfiguration,
                DeclaredVersion = declaredVersion,
                IsCompatible = false,
                Message = message,
                Diagnostic = new PackageDiagnostic(
                    DiagnosticCodes.InvalidFormatVersionConfiguration,
                    message,
                    DiagnosticSeverity.Error,
                    path)
            };
        }

        // Deduplicate and sort numerically
        var sortedSupported = parsedSupportedList
            .Distinct()
            .OrderBy(v => v)
            .ToList();

        var supportedSet = new HashSet<string>(sortedSupported.Select(v => v.ToString()), StringComparer.Ordinal);
        string supportedListStr = string.Join(", ", sortedSupported.Select(v => v.ToString()));

        // 2. Validate declaredVersion presence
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

        // 3. Syntax check on declaredVersion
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

        // 4. Supported check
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

        // 5. Numerical range comparison against supported versions
        var minSupported = sortedSupported[0];
        var maxSupported = sortedSupported[^1];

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

        if (parsedVersion > maxSupported)
        {
            // Future version exceeding the maximum supported version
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

        // 6. Intermediate unsupported version situated between minSupported and maxSupported
        return new PackageFormatCompatibilityResult
        {
            Status = PackageFormatCompatibilityStatus.UnsupportedIntermediate,
            DeclaredVersion = declaredVersion,
            ParsedVersion = parsedVersion,
            IsCompatible = false,
            CanMigrate = false,
            Message = $"Automation package formatVersion '{declaredVersion}' is an unsupported intermediate format version situated between supported versions ({supportedListStr}).",
            Diagnostic = new PackageDiagnostic(
                DiagnosticCodes.UnsupportedIntermediateFormatVersion,
                $"Automation package formatVersion '{declaredVersion}' is an unsupported intermediate format version situated between supported versions ({supportedListStr}).",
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

