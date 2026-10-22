using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;

namespace AutoPackages.Abstractions.Tests;

public class PackagingAndIndependenceTests
{
    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(Path.Combine(current, "AutoMAUI.slnx")))
            {
                return current;
            }
            var parent = Directory.GetParent(current);
            if (parent == null) break;
            current = parent.FullName;
        }
        throw new InvalidOperationException("Could not locate repository root containing AutoMAUI.slnx.");
    }

    [Fact]
    public void SDK_Csproj_HasNoPrivateImplementationReferences()
    {
        var repoRoot = FindRepoRoot();
        var sdkCsprojPath = Path.Combine(repoRoot, "src", "AutoPackages.Abstractions", "AutoPackages.Abstractions.csproj");

        Assert.True(File.Exists(sdkCsprojPath), $"SDK project file not found at {sdkCsprojPath}");

        var doc = XDocument.Load(sdkCsprojPath);
        var projectReferences = doc.Descendants("ProjectReference").ToList();

        // SDK must have ZERO internal project references
        Assert.Empty(projectReferences);

        // Verify package metadata in csproj
        var packageId = doc.Descendants("PackageId").FirstOrDefault()?.Value;
        Assert.Equal("AutoPackages.Abstractions", packageId);

        var version = doc.Descendants("Version").FirstOrDefault()?.Value;
        Assert.Equal("0.1.0", version);
    }

    [Fact]
    public void SampleTextService_Csproj_HasNoInternalProjectReferences()
    {
        var repoRoot = FindRepoRoot();
        var sampleCsprojPath = Path.Combine(repoRoot, "samples", "SampleTextService", "SampleTextService.csproj");

        Assert.True(File.Exists(sampleCsprojPath), $"Sample project file not found at {sampleCsprojPath}");

        var doc = XDocument.Load(sampleCsprojPath);
        var projectReferences = doc.Descendants("ProjectReference").ToList();

        // Sample must be built independently without project references
        Assert.Empty(projectReferences);

        var packageRefs = doc.Descendants("PackageReference").ToList();
        var abstractionsRef = packageRefs.FirstOrDefault(r => r.Attribute("Include")?.Value == "AutoPackages.Abstractions");

        Assert.NotNull(abstractionsRef);
        Assert.Equal("0.1.0", abstractionsRef.Attribute("Version")?.Value);
    }

    [Fact]
    public void StarterTemplate_Csproj_HasNoInternalProjectReferences()
    {
        var repoRoot = FindRepoRoot();
        var templateCsprojPath = Path.Combine(repoRoot, "templates", "AutoPackages.ServiceStarter", "AutoPackages.ServiceStarter.csproj");

        Assert.True(File.Exists(templateCsprojPath), $"Template project file not found at {templateCsprojPath}");

        var doc = XDocument.Load(templateCsprojPath);
        var projectReferences = doc.Descendants("ProjectReference").ToList();

        Assert.Empty(projectReferences);

        var packageRefs = doc.Descendants("PackageReference").ToList();
        var abstractionsRef = packageRefs.FirstOrDefault(r => r.Attribute("Include")?.Value == "AutoPackages.Abstractions");

        Assert.NotNull(abstractionsRef);
        Assert.Equal("0.1.0", abstractionsRef.Attribute("Version")?.Value);
    }

    [Fact]
    public void StarterTemplate_Config_IsValid()
    {
        var repoRoot = FindRepoRoot();
        var templateJsonPath = Path.Combine(repoRoot, "templates", "AutoPackages.ServiceStarter", ".template.config", "template.json");

        Assert.True(File.Exists(templateJsonPath), $"Template config file not found at {templateJsonPath}");

        var content = File.ReadAllText(templateJsonPath);
        Assert.Contains("\"identity\": \"AutoPackages.ServiceStarter\"", content);
        Assert.Contains("\"shortName\": \"autosharp-service\"", content);
    }

    [Fact]
    public void SdkPackage_CanBePacked_AndContainsExpectedArtifacts()
    {
        var repoRoot = FindRepoRoot();
        var tempOutDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Tests_" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempOutDir);
            var sdkProj = Path.Combine(repoRoot, "src", "AutoPackages.Abstractions", "AutoPackages.Abstractions.csproj");

            RunDotnet($"pack \"{sdkProj}\" --configuration Release --output \"{tempOutDir}\"");

            var nupkgPath = Path.Combine(tempOutDir, "AutoPackages.Abstractions.0.1.0.nupkg");
            Assert.True(File.Exists(nupkgPath), $"Expected nupkg not found at {nupkgPath}");

            // Inspect package contents using ZipArchive
            using var zip = ZipFile.OpenRead(nupkgPath);

            var entryNames = zip.Entries.Select(e => e.FullName).ToList();

            Assert.Contains("lib/net10.0/AutoPackages.Abstractions.dll", entryNames);
            Assert.Contains("lib/net10.0/AutoPackages.Abstractions.xml", entryNames);
            Assert.Contains("AutoPackages.Abstractions.nuspec", entryNames);

            // Read nuspec and verify zero private dependencies
            var nuspecEntry = zip.GetEntry("AutoPackages.Abstractions.nuspec");
            Assert.NotNull(nuspecEntry);

            using var stream = nuspecEntry.Open();
            var nuspecDoc = XDocument.Load(stream);
            var ns = nuspecDoc.Root?.GetDefaultNamespace() ?? XNamespace.None;

            var idElement = nuspecDoc.Descendants(ns + "id").FirstOrDefault();
            Assert.Equal("AutoPackages.Abstractions", idElement?.Value);

            var versionElement = nuspecDoc.Descendants(ns + "version").FirstOrDefault();
            Assert.Equal("0.1.0", versionElement?.Value);

            // Verify no dependencies other than targetFramework net10.0 group
            var dependencies = nuspecDoc.Descendants(ns + "dependency").ToList();
            Assert.Empty(dependencies);
        }
        finally
        {
            CleanupDirectory(tempOutDir);
        }
    }

    [Fact]
    public void SampleTextService_CompilesAndPacks_AgainstPackagedSDK()
    {
        var repoRoot = FindRepoRoot();
        var tempOutDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_SampleTest_" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempOutDir);
            var sdkProj = Path.Combine(repoRoot, "src", "AutoPackages.Abstractions", "AutoPackages.Abstractions.csproj");
            var sampleProj = Path.Combine(repoRoot, "samples", "SampleTextService", "SampleTextService.csproj");

            // 1. Pack SDK to temp directory
            RunDotnet($"pack \"{sdkProj}\" --configuration Release --output \"{tempOutDir}\"");

            // 2. Restore sample against temp directory
            RunDotnet($"restore \"{sampleProj}\" --source \"{tempOutDir}\" --source https://api.nuget.org/v3/index.json");

            // 3. Build sample
            RunDotnet($"build \"{sampleProj}\" --configuration Release --no-restore");

            // 4. Pack sample
            RunDotnet($"pack \"{sampleProj}\" --configuration Release --output \"{tempOutDir}\" --no-build");

            var sampleNupkgPath = Path.Combine(tempOutDir, "SampleTextService.1.0.0.nupkg");
            Assert.True(File.Exists(sampleNupkgPath), $"Sample nupkg not found at {sampleNupkgPath}");

            // Inspect sample package nuspec to verify dependency
            using var zip = ZipFile.OpenRead(sampleNupkgPath);
            var nuspecEntry = zip.GetEntry("SampleTextService.nuspec");
            Assert.NotNull(nuspecEntry);

            using var stream = nuspecEntry.Open();
            var nuspecDoc = XDocument.Load(stream);
            var ns = nuspecDoc.Root?.GetDefaultNamespace() ?? XNamespace.None;

            var dependencies = nuspecDoc.Descendants(ns + "dependency").ToList();
            var sdkDep = dependencies.FirstOrDefault(d => d.Attribute("id")?.Value == "AutoPackages.Abstractions");

            Assert.NotNull(sdkDep);
            Assert.Contains("0.1.0", sdkDep.Attribute("version")?.Value);
        }
        finally
        {
            CleanupDirectory(tempOutDir);
        }
    }

    [Fact]
    public void StarterTemplate_CompilesAndPacks_AgainstPackagedSDK()
    {
        var repoRoot = FindRepoRoot();
        var tempOutDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_StarterTest_" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempOutDir);
            var sdkProj = Path.Combine(repoRoot, "src", "AutoPackages.Abstractions", "AutoPackages.Abstractions.csproj");
            var starterProj = Path.Combine(repoRoot, "templates", "AutoPackages.ServiceStarter", "AutoPackages.ServiceStarter.csproj");

            // 1. Pack SDK to temp directory
            RunDotnet($"pack \"{sdkProj}\" --configuration Release --output \"{tempOutDir}\"");

            // 2. Restore starter against temp directory
            RunDotnet($"restore \"{starterProj}\" --source \"{tempOutDir}\" --source https://api.nuget.org/v3/index.json");

            // 3. Build starter
            RunDotnet($"build \"{starterProj}\" --configuration Release --no-restore");

            // 4. Pack starter
            RunDotnet($"pack \"{starterProj}\" --configuration Release --output \"{tempOutDir}\" --no-build");

            var starterNupkgPath = Path.Combine(tempOutDir, "AutoPackages.ServiceStarter.1.0.0.nupkg");
            Assert.True(File.Exists(starterNupkgPath), $"Starter nupkg not found at {starterNupkgPath}");
        }
        finally
        {
            CleanupDirectory(tempOutDir);
        }
    }

    private static void RunDotnet(string arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"dotnet {arguments} failed with code {process.ExitCode}:\n{output}\n{error}");
    }

    private static void CleanupDirectory(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}

