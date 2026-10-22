using System.IO.Compression;
using System.Text;

namespace AutoPackages.Tests;

/// <summary>
/// Helper for generating deterministic in-memory NuGet package (.nupkg) fixtures for unit testing.
/// </summary>
public static class ServicePackageTestHelper
{
    /// <summary>
    /// Creates an in-memory .nupkg ZIP stream with the given nuspec content and optional files.
    /// </summary>
    public static MemoryStream CreatePackageStream(
        string packageId,
        string nuspecContent,
        IDictionary<string, byte[]>? additionalFiles = null)
    {
        var memStream = new MemoryStream();
        using (var archive = new ZipArchive(memStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            // 1. Add .nuspec entry
            var nuspecEntry = archive.CreateEntry($"{packageId}.nuspec", CompressionLevel.Optimal);
            using (var writer = new StreamWriter(nuspecEntry.Open(), Encoding.UTF8))
            {
                writer.Write(nuspecContent);
            }

            // 2. Add additional files (assemblies, assets, etc.)
            if (additionalFiles != null)
            {
                foreach (var (path, bytes) in additionalFiles)
                {
                    var fileEntry = archive.CreateEntry(path, CompressionLevel.Optimal);
                    using var stream = fileEntry.Open();
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
        }

        memStream.Position = 0;
        return memStream;
    }

    /// <summary>
    /// Builds a valid standard .nuspec XML string for testing.
    /// </summary>
    public static string CreateValidNuspec(
        string packageId = "MyCompany.TestService",
        string version = "1.0.0",
        string? targetFramework = "net10.0",
        bool includeSdkDependency = true,
        IEnumerable<string>? extraDependencies = null,
        string? tags = "automaui autosharp service plugin")
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine("<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\">");
        sb.AppendLine("  <metadata>");
        sb.AppendLine($"    <id>{packageId}</id>");
        sb.AppendLine($"    <version>{version}</version>");
        sb.AppendLine("    <authors>AutoMAUI Authors</authors>");
        sb.AppendLine("    <description>Test service package for AutoSharp.</description>");
        if (!string.IsNullOrEmpty(tags))
        {
            sb.AppendLine($"    <tags>{tags}</tags>");
        }
        sb.AppendLine("    <dependencies>");

        if (!string.IsNullOrEmpty(targetFramework))
        {
            sb.AppendLine($"      <group targetFramework=\"{targetFramework}\">");
            if (includeSdkDependency)
            {
                sb.AppendLine("        <dependency id=\"AutoPackages.Abstractions\" version=\"0.1.0\" exclude=\"Build,Analyzers\" />");
            }
            if (extraDependencies != null)
            {
                foreach (var dep in extraDependencies)
                {
                    sb.AppendLine($"        {dep}");
                }
            }
            sb.AppendLine("      </group>");
        }
        else
        {
            if (includeSdkDependency)
            {
                sb.AppendLine("      <dependency id=\"AutoPackages.Abstractions\" version=\"0.1.0\" />");
            }
            if (extraDependencies != null)
            {
                foreach (var dep in extraDependencies)
                {
                    sb.AppendLine($"      {dep}");
                }
            }
        }

        sb.AppendLine("    </dependencies>");
        sb.AppendLine("  </metadata>");
        sb.AppendLine("</package>");
        return sb.ToString();
    }

    /// <summary>
    /// Gets the bytes of the current test assembly (which contains compiled test services).
    /// </summary>
    public static byte[] GetCurrentAssemblyBytes()
    {
        var path = typeof(ServicePackageTestHelper).Assembly.Location;
        return File.ReadAllBytes(path);
    }

    /// <summary>
    /// Gets the bytes of the compiled SampleTextService.dll fixture.
    /// </summary>
    public static byte[] GetValidSampleAssemblyBytes()
    {
        var repoRoot = FindRepoRoot();
        var releasePath = Path.Combine(repoRoot, "samples", "SampleTextService", "bin", "Release", "net10.0", "SampleTextService.dll");
        if (File.Exists(releasePath))
        {
            return File.ReadAllBytes(releasePath);
        }
        var debugPath = Path.Combine(repoRoot, "samples", "SampleTextService", "bin", "Debug", "net10.0", "SampleTextService.dll");
        if (File.Exists(debugPath))
        {
            return File.ReadAllBytes(debugPath);
        }
        throw new FileNotFoundException($"SampleTextService.dll not found in Release or Debug output directories under {repoRoot}.");
    }

    /// <summary>
    /// Gets the bytes of an ordinary non-service assembly (e.g. AutoCore.dll) that has no service attributes.
    /// </summary>
    public static byte[] GetOrdinaryAssemblyBytes()
    {
        var path = typeof(AutoCore.PackageDiagnostic).Assembly.Location;
        return File.ReadAllBytes(path);
    }

    /// <summary>
    /// Finds the repository root by locating AutoMAUI.slnx.
    /// </summary>
    public static string FindRepoRoot()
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
}
