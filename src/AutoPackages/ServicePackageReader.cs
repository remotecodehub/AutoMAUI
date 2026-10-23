using System.IO.Compression;
using System.Xml.Linq;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages;

/// <summary>
/// Reads and extracts metadata from NuGet package (.nupkg) archives deterministically.
/// </summary>
public sealed class ServicePackageReader : IServicePackageReader
{
    private readonly ServicePackageAssemblyInspector _assemblyInspector = new();

    /// <inheritdoc />
    public ServicePackageInfo Read(string packagePath, ServicePackageValidationOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);

        if (!File.Exists(packagePath))
        {
            throw new FileNotFoundException($"Package file not found at: {packagePath}", packagePath);
        }

        using var stream = File.OpenRead(packagePath);
        return Read(stream, options, Path.GetFileName(packagePath));
    }

    /// <inheritdoc />
    public ServicePackageInfo Read(Stream packageStream, ServicePackageValidationOptions? options = null, string? packageDisplayName = null)
    {
        ArgumentNullException.ThrowIfNull(packageStream);
        options ??= new ServicePackageValidationOptions();

        using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);

        // Safety limit checks
        if (archive.Entries.Count > options.MaxEntryCount)
        {
            throw new InvalidOperationException($"Package entry count ({archive.Entries.Count}) exceeds maximum allowed limit ({options.MaxEntryCount}).");
        }

        long totalUncompressed = 0;
        var entryPaths = new List<string>(archive.Entries.Count);

        foreach (var entry in archive.Entries)
        {
            if (entry.Length > options.MaxSingleFileSize)
            {
                throw new InvalidOperationException($"Entry '{entry.FullName}' size ({entry.Length} bytes) exceeds single file limit ({options.MaxSingleFileSize} bytes).");
            }

            totalUncompressed += entry.Length;
            if (totalUncompressed > options.MaxTotalUncompressedSize)
            {
                throw new InvalidOperationException($"Total uncompressed size ({totalUncompressed} bytes) exceeds maximum allowed limit ({options.MaxTotalUncompressedSize} bytes).");
            }

            entryPaths.Add(entry.FullName);
        }

        // Locate .nuspec
        var nuspecEntry = archive.Entries.FirstOrDefault(e =>
            e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) &&
            !e.FullName.Contains('/', StringComparison.Ordinal));

        nuspecEntry ??= archive.Entries.FirstOrDefault(e =>
            e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));

        if (nuspecEntry == null)
        {
            throw new InvalidDataException("Package archive does not contain a .nuspec manifest.");
        }

        using var nuspecStream = nuspecEntry.Open();
        var metadata = ParseNuspec(nuspecStream, entryPaths);

        // Discover service descriptors in compatible assemblies
        var discoveredServices = new List<ServiceDescriptor>();
        bool isMarkedAsService = false;

        // Check tags for service markers
        if (metadata.Tags?.Any(t => string.Equals(t, "service", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(t, "plugin", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(t, "autosharp", StringComparison.OrdinalIgnoreCase)) == true)
        {
            isMarkedAsService = true;
        }

        // Inspect assemblies in lib/
        var assemblyEntries = archive.Entries.Where(e =>
            e.FullName.StartsWith("lib/", StringComparison.OrdinalIgnoreCase) &&
            e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var asmEntry in assemblyEntries)
        {
            using var asmStream = asmEntry.Open();
            // Read into MemoryStream for seeking
            using var memStream = new MemoryStream();
            asmStream.CopyTo(memStream);
            memStream.Position = 0;

            var inspection = _assemblyInspector.Inspect(memStream, asmEntry.FullName);
            if (inspection.FoundAnyServiceMarker)
            {
                isMarkedAsService = true;
            }

            if (inspection.Services.Count > 0)
            {
                discoveredServices.AddRange(inspection.Services);
            }
        }

        return new ServicePackageInfo(metadata, isMarkedAsService, entryPaths, discoveredServices);
    }

    /// <summary>
    /// Parses a .nuspec XML stream and extracts package metadata.
    /// </summary>
    public static ServicePackageMetadata ParseNuspec(Stream nuspecStream, IReadOnlyList<string>? packageEntries = null)
    {
        var doc = XDocument.Load(nuspecStream);
        var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;
        var metadataElem = doc.Root?.Element(ns + "metadata") ?? doc.Root?.Element("metadata");

        if (metadataElem == null)
        {
            throw new InvalidDataException("Invalid .nuspec: missing <metadata> element.");
        }

        var mns = metadataElem.GetDefaultNamespace();

        string packageId = metadataElem.Element(mns + "id")?.Value?.Trim() ?? string.Empty;
        string packageVersion = metadataElem.Element(mns + "version")?.Value?.Trim() ?? string.Empty;
        string? title = metadataElem.Element(mns + "title")?.Value?.Trim();
        string? description = metadataElem.Element(mns + "description")?.Value?.Trim();
        string? authors = metadataElem.Element(mns + "authors")?.Value?.Trim();
        string? license = metadataElem.Element(mns + "license")?.Value?.Trim();

        var tagsRaw = metadataElem.Element(mns + "tags")?.Value;
        var tags = !string.IsNullOrWhiteSpace(tagsRaw)
            ? tagsRaw.Split(new[] { ' ', ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : new List<string>();

        // Dependencies
        var depGroups = new List<ServicePackageDependencyGroup>();
        var allDeps = new List<ServicePackageDependency>();

        var depsElem = metadataElem.Element(mns + "dependencies");
        if (depsElem != null)
        {
            var dns = depsElem.GetDefaultNamespace();

            // Check for grouped dependencies
            var groups = depsElem.Elements(dns + "group").ToList();
            if (groups.Count > 0)
            {
                foreach (var g in groups)
                {
                    var tfm = g.Attribute("targetFramework")?.Value?.Trim();
                    var gDeps = new List<ServicePackageDependency>();

                    foreach (var d in g.Elements(dns + "dependency"))
                    {
                        var depId = d.Attribute("id")?.Value?.Trim() ?? string.Empty;
                        var depVer = d.Attribute("version")?.Value?.Trim();
                        var dep = new ServicePackageDependency(depId, depVer, tfm);
                        gDeps.Add(dep);
                        allDeps.Add(dep);
                    }

                    depGroups.Add(new ServicePackageDependencyGroup(tfm, gDeps));
                }
            }
            else
            {
                // Flat dependencies (no group)
                var flatDeps = new List<ServicePackageDependency>();
                foreach (var d in depsElem.Elements(dns + "dependency"))
                {
                    var depId = d.Attribute("id")?.Value?.Trim() ?? string.Empty;
                    var depVer = d.Attribute("version")?.Value?.Trim();
                    var dep = new ServicePackageDependency(depId, depVer);
                    flatDeps.Add(dep);
                    allDeps.Add(dep);
                }

                if (flatDeps.Count > 0)
                {
                    depGroups.Add(new ServicePackageDependencyGroup(null, flatDeps));
                }
            }
        }

        // Frameworks and assemblies from entries
        var targetFrameworks = new List<string>();
        var assemblyFiles = new List<string>();

        if (packageEntries != null)
        {
            foreach (var path in packageEntries)
            {
                if (path.StartsWith("lib/", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = path.Split('/');
                    if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
                    {
                        var tfm = parts[1];
                        if (!targetFrameworks.Contains(tfm, StringComparer.OrdinalIgnoreCase))
                        {
                            targetFrameworks.Add(tfm);
                        }
                    }

                    if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        assemblyFiles.Add(path);
                    }
                }
            }
        }

        // If no lib entries present, harvest frameworks from dependency groups
        if (targetFrameworks.Count == 0 && depGroups.Count > 0)
        {
            foreach (var g in depGroups)
            {
                if (!string.IsNullOrWhiteSpace(g.TargetFramework) &&
                    !targetFrameworks.Contains(g.TargetFramework, StringComparer.OrdinalIgnoreCase))
                {
                    targetFrameworks.Add(g.TargetFramework);
                }
            }
        }

        return new ServicePackageMetadata(
            PackageId: packageId,
            PackageVersion: packageVersion,
            Title: title,
            Description: description,
            Authors: authors,
            License: license,
            Tags: tags,
            TargetFrameworks: targetFrameworks,
            DependencyGroups: depGroups,
            AllDependencies: allDeps,
            AssemblyFiles: assemblyFiles);
    }
}

