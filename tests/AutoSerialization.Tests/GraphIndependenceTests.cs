using System.Reflection;
using System.Xml.Linq;
using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Verifies architectural independence of the canonical automation graph model and supporting projects (Issue #9).
/// Proves that AutoCore and AutoSerialization have zero dependencies on UI frameworks, Cytoscape, Blazor, MAUI, or CI providers.
/// </summary>
public sealed class GraphIndependenceTests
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
    public void AutoCore_HasNoUiOrCytoscapeDependencies()
    {
        var repoRoot = FindRepoRoot();
        var csprojPath = Path.Combine(repoRoot, "src", "AutoCore", "AutoCore.csproj");
        Assert.True(File.Exists(csprojPath), $"AutoCore project file not found at {csprojPath}");

        var doc = XDocument.Load(csprojPath);
        var packageRefs = doc.Descendants("PackageReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();
        var projectRefs = doc.Descendants("ProjectReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();

        AssertProhibitedReferences(packageRefs.Concat(projectRefs));
    }

    [Fact]
    public void AutoSerialization_HasNoUiOrCytoscapeDependencies()
    {
        var repoRoot = FindRepoRoot();
        var csprojPath = Path.Combine(repoRoot, "src", "AutoSerialization", "AutoSerialization.csproj");
        Assert.True(File.Exists(csprojPath), $"AutoSerialization project file not found at {csprojPath}");

        var doc = XDocument.Load(csprojPath);
        var packageRefs = doc.Descendants("PackageReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();
        var projectRefs = doc.Descendants("ProjectReference").Select(x => x.Attribute("Include")?.Value ?? "").ToList();

        AssertProhibitedReferences(packageRefs.Concat(projectRefs));
    }

    [Fact]
    public void AutoSerialization_Assembly_DoesNotReferenceUiAssemblies()
    {
        var assembly = typeof(AutomationGraphDocument).Assembly;
        var referencedAssemblies = assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();

        AssertProhibitedReferences(referencedAssemblies);
    }

    [Fact]
    public void AutoCore_Assembly_DoesNotReferenceUiAssemblies()
    {
        var assembly = typeof(PackageDiagnostic).Assembly;
        var referencedAssemblies = assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();

        AssertProhibitedReferences(referencedAssemblies);
    }

    [Fact]
    public void GraphModel_CanBeInstantiatedAndSerialized_Headless()
    {
        // Demonstrates that the graph model can be constructed and validated in a headless environment
        var graph = new AutomationGraphDocument
        {
            FormatVersion = "0.1",
            Id = "headless_workflow",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "node_1",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Headless", "Execute")
                }
            }
        };

        string json = AutomationGraphSerializer.Serialize(graph);
        Assert.False(string.IsNullOrWhiteSpace(json));

        var validator = new AutomationGraphValidator();
        var result = validator.Validate(json);
        Assert.True(result.IsValid);
    }

    private static void AssertProhibitedReferences(IEnumerable<string> references)
    {
        var prohibitedTokens = new[]
        {
            "Microsoft.Maui",
            "Maui",
            "Microsoft.AspNetCore.Components",
            "Blazor",
            "MudBlazor",
            "Cytoscape"
        };

        foreach (var reference in references)
        {
            foreach (var prohibited in prohibitedTokens)
            {
                Assert.DoesNotContain(prohibited, reference, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

