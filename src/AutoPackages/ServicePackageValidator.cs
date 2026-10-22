using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AutoCore;
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Metadata;
using DiagnosticSeverity = AutoCore.DiagnosticSeverity;

namespace AutoPackages;

/// <summary>
/// Validates NuGet service packages (.nupkg) deterministically against the AutoSharp service contract.
/// Ensures packages are verified, inspected, and validated without executing plugin code.
/// </summary>
public sealed class ServicePackageValidator : IServicePackageValidator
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

    private readonly ServicePackageAssemblyInspector _assemblyInspector;

    /// <summary>
    /// Initializes a new instance of the <see cref="ServicePackageValidator"/> class.
    /// </summary>
    /// <param name="assemblyInspector">Optional assembly inspector.</param>
    public ServicePackageValidator(ServicePackageAssemblyInspector? assemblyInspector = null)
    {
        _assemblyInspector = assemblyInspector ?? new ServicePackageAssemblyInspector();
    }

    /// <inheritdoc />
    public ServicePackageValidationResult Validate(string packagePath, ServicePackageValidationOptions? options = null)
    {
        options ??= new ServicePackageValidationOptions();

        if (string.IsNullOrWhiteSpace(packagePath))
        {
            return ServicePackageValidationResult.Corrupt(
                ServicePackageDiagnosticCodes.PackageNotFound,
                "Package file path cannot be null or empty.");
        }

        if (!File.Exists(packagePath))
        {
            return ServicePackageValidationResult.Corrupt(
                ServicePackageDiagnosticCodes.PackageNotFound,
                $"Package file was not found at: {packagePath}",
                packagePath);
        }

        try
        {
            using var stream = File.OpenRead(packagePath);
            return Validate(stream, options, Path.GetFileName(packagePath));
        }
        catch (Exception ex)
        {
            return ServicePackageValidationResult.Corrupt(
                ServicePackageDiagnosticCodes.CorruptPackageArchive,
                $"Failed to read package file '{packagePath}': {ex.Message}",
                packagePath);
        }
    }

    /// <inheritdoc />
    public ServicePackageValidationResult Validate(Stream packageStream, ServicePackageValidationOptions? options = null, string? packageDisplayName = null)
    {
        options ??= new ServicePackageValidationOptions();
        var result = new ServicePackageValidationResult();
        string display = packageDisplayName ?? "package.nupkg";

        if (packageStream == null || !packageStream.CanRead)
        {
            return ServicePackageValidationResult.Corrupt(
                ServicePackageDiagnosticCodes.PackageNotFound,
                "Package stream cannot be null or unreadable.",
                display);
        }

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception ex)
        {
            return ServicePackageValidationResult.Corrupt(
                ServicePackageDiagnosticCodes.CorruptPackageArchive,
                $"Package stream is not a valid ZIP archive: {ex.Message}",
                display);
        }

        using (archive)
        {
            // 1. Resource safety checks
            if (archive.Entries.Count > options.MaxEntryCount)
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.ResourceSafetyViolation,
                    $"Package contains {archive.Entries.Count} entries, exceeding limit of {options.MaxEntryCount}.",
                    display);
                return result;
            }

            long totalUncompressedSize = 0;
            var entryNames = new List<string>(archive.Entries.Count);

            foreach (var entry in archive.Entries)
            {
                if (entry.Length > options.MaxSingleFileSize)
                {
                    result.Classification = ServicePackageClassification.Invalid;
                    result.AddError(
                        ServicePackageDiagnosticCodes.ResourceSafetyViolation,
                        $"Entry '{entry.FullName}' size ({entry.Length} bytes) exceeds limit of {options.MaxSingleFileSize} bytes.",
                        entry.FullName);
                    return result;
                }

                totalUncompressedSize += entry.Length;
                if (totalUncompressedSize > options.MaxTotalUncompressedSize)
                {
                    result.Classification = ServicePackageClassification.Invalid;
                    result.AddError(
                        ServicePackageDiagnosticCodes.ResourceSafetyViolation,
                        $"Total uncompressed package size ({totalUncompressedSize} bytes) exceeds limit of {options.MaxTotalUncompressedSize} bytes.",
                        display);
                    return result;
                }

                entryNames.Add(entry.FullName);
            }

            // 2. Locate .nuspec
            var nuspecEntry = archive.Entries.FirstOrDefault(e =>
                e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) &&
                !e.FullName.Contains('/', StringComparison.Ordinal));

            nuspecEntry ??= archive.Entries.FirstOrDefault(e =>
                e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));

            if (nuspecEntry == null)
            {
                result.Classification = ServicePackageClassification.Corrupted;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingNuspec,
                    "Package archive does not contain a .nuspec manifest.",
                    display);
                return result;
            }

            // 3. Parse .nuspec
            ServicePackageMetadata metadata;
            try
            {
                using var nuspecStream = nuspecEntry.Open();
                metadata = ServicePackageReader.ParseNuspec(nuspecStream, entryNames);
                result.PackageMetadata = metadata;
            }
            catch (Exception ex)
            {
                result.Classification = ServicePackageClassification.Corrupted;
                result.AddError(
                    ServicePackageDiagnosticCodes.InvalidNuspec,
                    $"Failed to parse .nuspec manifest: {ex.Message}",
                    nuspecEntry.FullName);
                return result;
            }

            // 4. Validate Package Identity & Version
            if (string.IsNullOrWhiteSpace(metadata.PackageId))
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingPackageIdentity,
                    "Package manifest (.nuspec) must declare a non-empty <id>.",
                    nuspecEntry.FullName);
            }
            else if (!IsValidPackageId(metadata.PackageId))
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.InvalidPackageIdentity,
                    $"Package id '{metadata.PackageId}' does not conform to valid package identity naming rules.",
                    metadata.PackageId);
            }

            if (string.IsNullOrWhiteSpace(metadata.PackageVersion))
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingPackageVersion,
                    "Package manifest (.nuspec) must declare a non-empty <version>.",
                    nuspecEntry.FullName);
            }
            else if (!IsValidSingleVersion(metadata.PackageVersion))
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.InvalidPackageVersion,
                    $"Package version '{metadata.PackageVersion}' is not a valid semantic version string.",
                    metadata.PackageVersion);
            }

            // 5. Check Assemblies in lib/
            var libAssemblies = archive.Entries.Where(e =>
                e.FullName.StartsWith("lib/", StringComparison.OrdinalIgnoreCase) &&
                e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();

            if (libAssemblies.Count == 0)
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingTargetFramework,
                    "Package does not contain any compiled assemblies under 'lib/' directory.",
                    display);
                return result;
            }

            // 6. Check Target Framework Compatibility
            var compatibleAssemblies = libAssemblies.Where(e =>
                IsAssemblyFrameworkCompatible(e.FullName, options.TargetFramework)).ToList();

            if (compatibleAssemblies.Count == 0)
            {
                var foundFrameworks = metadata.TargetFrameworks?.Count > 0
                    ? string.Join(", ", metadata.TargetFrameworks)
                    : "none declared";

                result.Classification = ServicePackageClassification.Incompatible;
                result.AddError(
                    ServicePackageDiagnosticCodes.IncompatibleTargetFramework,
                    $"Package does not contain assemblies compatible with target framework '{options.TargetFramework}'. Found frameworks: [{foundFrameworks}].",
                    display);
                return result;
            }

            // 7. Check Dependency on AutoPackages.Abstractions
            bool declaresSdkDependency = metadata.AllDependencies?.Any(d =>
                string.Equals(d.Id, "AutoPackages.Abstractions", StringComparison.OrdinalIgnoreCase)) ?? false;

            // 8. Validate All Declared Dependencies
            if (options.StrictDependencyValidation && metadata.AllDependencies != null)
            {
                var seenDependenciesByGroup = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

                foreach (var dep in metadata.AllDependencies)
                {
                    if (string.IsNullOrWhiteSpace(dep.Id) || !IsValidPackageId(dep.Id))
                    {
                        result.Classification = ServicePackageClassification.Invalid;
                        result.AddError(
                            ServicePackageDiagnosticCodes.InvalidDependency,
                            $"Declared dependency has missing or invalid package ID: '{dep.Id}'.",
                            dep.Id);
                    }

                    if (!string.IsNullOrWhiteSpace(dep.Version) && !IsValidVersionOrRange(dep.Version))
                    {
                        result.Classification = ServicePackageClassification.Invalid;
                        result.AddError(
                            ServicePackageDiagnosticCodes.InvalidDependencyVersion,
                            $"Declared dependency '{dep.Id}' has an invalid version or range constraint: '{dep.Version}'.",
                            dep.Version);
                    }

                    var groupKey = dep.TargetFramework ?? string.Empty;
                    if (!seenDependenciesByGroup.TryGetValue(groupKey, out var seenSet))
                    {
                        seenSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        seenDependenciesByGroup[groupKey] = seenSet;
                    }

                    if (!seenSet.Add(dep.Id))
                    {
                        result.Classification = ServicePackageClassification.Invalid;
                        result.AddError(
                            ServicePackageDiagnosticCodes.ConflictingDependencies,
                            $"Duplicate or conflicting dependency '{dep.Id}' declared in target framework group '{groupKey}'.",
                            dep.Id);
                    }
                }
            }

            // 9. Inspect Compatible Assemblies via Static Metadata Inspector
            bool anyAssemblyReferencesSdk = false;
            bool anyAssemblyHasServiceMarker = false;
            bool anyAssemblyHasImplementation = false;
            var inspectedServices = new List<ServiceDescriptor>();
            var contractDiagnostics = new List<PackageDiagnostic>();

            foreach (var asmEntry in compatibleAssemblies)
            {
                using var asmStream = asmEntry.Open();
                using var memStream = new MemoryStream();
                asmStream.CopyTo(memStream);
                memStream.Position = 0;

                var inspection = _assemblyInspector.Inspect(memStream, asmEntry.FullName);

                if (!inspection.HasValidMetadata)
                {
                    result.Classification = ServicePackageClassification.Invalid;
                    result.AddError(
                        ServicePackageDiagnosticCodes.InvalidAssemblyMetadata,
                        $"Assembly '{asmEntry.FullName}' contains invalid or corrupted PE/metadata: {inspection.ErrorMessage}",
                        asmEntry.FullName);
                    continue;
                }

                if (inspection.ReferencesAutoPackagesAbstractions)
                {
                    anyAssemblyReferencesSdk = true;
                }

                if (inspection.FoundAnyServiceMarker)
                {
                    anyAssemblyHasServiceMarker = true;
                }

                if (inspection.FoundServiceImplementation)
                {
                    anyAssemblyHasImplementation = true;
                }

                // Collect service descriptors
                foreach (var svc in inspection.Services)
                {
                    inspectedServices.Add(svc);
                }

                // Collect contract validation diagnostics
                foreach (var validation in inspection.ContractValidationResults)
                {
                    if (!validation.IsValid)
                    {
                        foreach (var diag in validation.Diagnostics)
                        {
                            var severity = diag.Severity == AutoPackages.Abstractions.DiagnosticSeverity.Warning
                                ? AutoCore.DiagnosticSeverity.Warning
                                : diag.Severity == AutoPackages.Abstractions.DiagnosticSeverity.Info
                                    ? AutoCore.DiagnosticSeverity.Info
                                    : AutoCore.DiagnosticSeverity.Error;

                            contractDiagnostics.Add(new PackageDiagnostic(
                                ServicePackageDiagnosticCodes.InvalidServiceMetadata,
                                $"[{diag.Code}] {diag.Message}",
                                severity,
                                diag.Target));
                        }
                    }
                }
            }

            // 10. Service Package Identification & Classification
            bool hasServiceTags = metadata.Tags?.Any(t =>
                string.Equals(t, "service", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "plugin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "autosharp", StringComparison.OrdinalIgnoreCase)) ?? false;

            // Scenario A: Ordinary NuGet library
            // If neither the nuspec declares AutoPackages.Abstractions, nor do assemblies reference it or have markers
            if (!declaresSdkDependency && !anyAssemblyReferencesSdk && !anyAssemblyHasServiceMarker && !hasServiceTags)
            {
                return ServicePackageValidationResult.NotAService(
                    $"Package '{metadata.PackageId}' is an ordinary NuGet library and does not declare or satisfy the AutoSharp service package contract.",
                    metadata,
                    display);
            }

            // Scenario B: Service marker missing on assembly
            if (!anyAssemblyHasServiceMarker)
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingServiceMarker,
                    $"Package '{metadata.PackageId}' claims or references service contracts, but contains no assemblies decorated with [{nameof(AutoSharpServiceAttribute)}].",
                    display);
                return result;
            }

            // Scenario C: Service implementation missing
            if (!anyAssemblyHasImplementation || inspectedServices.Count == 0)
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingServiceImplementation,
                    $"Package '{metadata.PackageId}' contains service markers, but no public class implementing {nameof(IAutoSharpService)} was found.",
                    display);
                return result;
            }

            // Scenario D: Missing SDK dependency declaration in .nuspec
            if (!declaresSdkDependency)
            {
                result.Classification = ServicePackageClassification.Invalid;
                result.AddError(
                    ServicePackageDiagnosticCodes.MissingSdkDependency,
                    $"Service package '{metadata.PackageId}' contains service implementations but does not declare a dependency on AutoPackages.Abstractions in its .nuspec.",
                    nuspecEntry.FullName);
            }

            // Scenario E: Contract Version Compatibility
            foreach (var svc in inspectedServices)
            {
                if (!options.SupportedContractVersions.Contains(svc.ContractVersion))
                {
                    result.Classification = ServicePackageClassification.Incompatible;
                    var supportedList = string.Join(", ", options.SupportedContractVersions);
                    result.AddError(
                        ServicePackageDiagnosticCodes.UnsupportedContractVersion,
                        $"Service '{svc.Id}' targets contract version '{svc.ContractVersion}' which is not supported by the consumer. Supported versions: [{supportedList}].",
                        svc.Id);
                }

                // Scenario F: Inconsistent Service ID check
                if (options.RequireMatchingServiceId &&
                    !string.Equals(svc.Id, metadata.PackageId, StringComparison.OrdinalIgnoreCase))
                {
                    result.AddWarning(
                        ServicePackageDiagnosticCodes.InconsistentServiceIdentity,
                        $"Service identifier '{svc.Id}' does not match NuGet package identifier '{metadata.PackageId}'.",
                        svc.Id);
                }
            }

            // Scenario G: Contract metadata errors
            if (contractDiagnostics.Count > 0)
            {
                result.Classification = ServicePackageClassification.Invalid;
                foreach (var diag in contractDiagnostics)
                {
                    result.AddDiagnostic(diag);
                }
            }

            // If any error exists, ensure classification is not Valid
            if (result.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                if (result.Classification == ServicePackageClassification.Valid)
                {
                    result.Classification = ServicePackageClassification.Invalid;
                }
            }
            else
            {
                result.Classification = ServicePackageClassification.Valid;
                foreach (var svc in inspectedServices)
                {
                    result.AddService(svc);
                }
            }

            return result;
        }
    }

    private static bool IsAssemblyFrameworkCompatible(string entryPath, string requiredFramework)
    {
        // Path pattern: lib/<tfm>/...
        var parts = entryPath.Split('/');
        if (parts.Length < 2 || !string.Equals(parts[0], "lib", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var tfm = parts[1].ToLowerInvariant();
        var req = requiredFramework.ToLowerInvariant();

        if (tfm == req)
        {
            return true;
        }

        // Compatibility rules for net10.0 consumer
        if (req == "net10.0")
        {
            return tfm is "net10.0" or "net9.0" or "net8.0" or "netstandard2.1" or "netstandard2.0";
        }

        if (req == "net9.0")
        {
            return tfm is "net9.0" or "net8.0" or "netstandard2.1" or "netstandard2.0";
        }

        return false;
    }

    private static bool IsValidPackageId(string? packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId)) return false;
        if (packageId.Length > 128) return false;
        if (packageId.Contains("..", StringComparison.Ordinal)) return false;

        return PackageIdRegex.IsMatch(packageId);
    }

    private static bool IsValidSingleVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        return VersionPartRegex.IsMatch(version.Trim());
    }

    private static bool IsValidVersionOrRange(string? versionOrRange)
    {
        if (string.IsNullOrWhiteSpace(versionOrRange)) return false;
        var trimmed = versionOrRange.Trim();

        if (VersionPartRegex.IsMatch(trimmed)) return true;
        if (FloatingVersionRegex.IsMatch(trimmed) && trimmed.EndsWith('*')) return true;
        if (OperatorVersionRegex.IsMatch(trimmed)) return true;

        if ((trimmed.StartsWith('[') || trimmed.StartsWith('(')) &&
            (trimmed.EndsWith(']') || trimmed.EndsWith(')')))
        {
            var inner = trimmed[1..^1].Trim();
            if (string.IsNullOrWhiteSpace(inner)) return false;

            int commaIndex = inner.IndexOf(',');
            if (commaIndex < 0)
            {
                return trimmed[0] == '[' && trimmed[^1] == ']' && IsValidSingleVersion(inner);
            }

            string minStr = inner[..commaIndex].Trim();
            string maxStr = inner[(commaIndex + 1)..].Trim();

            if (string.IsNullOrEmpty(minStr) && string.IsNullOrEmpty(maxStr)) return false;
            if (!string.IsNullOrEmpty(minStr) && !IsValidSingleVersion(minStr)) return false;
            if (!string.IsNullOrEmpty(maxStr) && !IsValidSingleVersion(maxStr)) return false;

            var parsedMin = !string.IsNullOrEmpty(minStr) ? TryNormalizeToSystemVersion(minStr) : null;
            var parsedMax = !string.IsNullOrEmpty(maxStr) ? TryNormalizeToSystemVersion(maxStr) : null;

            if (parsedMin != null && parsedMax != null)
            {
                if (parsedMin > parsedMax)
                {
                    return false;
                }

                if (parsedMin == parsedMax && (trimmed[0] != '[' || trimmed[^1] != ']'))
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    private static Version? TryNormalizeToSystemVersion(string v)
    {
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
