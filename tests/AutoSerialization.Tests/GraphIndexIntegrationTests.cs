using System.IO.Compression;
using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Tests verifying the integration between index.json manifests and automation graph documents.
/// Ensures that entrypoint resolution, container extraction, package-level graph validation,
/// and graph loading from archives and workspace directories work properly.
/// </summary>
public sealed class GraphIndexIntegrationTests
{
    private readonly AutomationPackageService _packageService = new();

    [Fact]
    public async Task Manifest_WithGraphEntrypoint_ValidatesSuccessfully()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.GraphedAutomation",
          "version": "1.0.0",
          "entrypoint": {
            "kind": "graph",
            "path": "automation/graph.json",
            "description": "Primary automation graph entrypoint"
          }
        }
        """;

        var result = await _packageService.ValidateManifestAsync(manifestJson);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task Manifest_WithGraphShorthandEntrypoint_InfersGraphKind()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.ShorthandGraphAutomation",
          "version": "1.0.0",
          "entrypoint": "automation/graph.json"
        }
        """;

        var manifest = AutomationManifestSerializer.Deserialize(manifestJson);

        Assert.NotNull(manifest.Entrypoint);
        Assert.Equal("graph", manifest.Entrypoint.Kind);
        Assert.Equal("automation/graph.json", manifest.Entrypoint.Path);

        var result = await _packageService.ValidateManifestAsync(manifestJson);
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Manifest_ReferencingNonExistentGraph_InWorkspace_ReportsEntrypointNotFound()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GraphIntegration_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.MissingGraph",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "graph",
                "path": "automation/graph.json"
              }
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "index.json"), manifestJson);

            var options = new PackageValidationOptions
            {
                RequireFullManifest = true,
                ValidateReferencedFilesExist = true
            };

            var result = await _packageService.ValidateWorkspaceAsync(tempDir, options);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task PackageValidation_WithValidateGraphDocuments_ValidatesReferencedGraph()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GraphIntegration_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.ValidGraphPackage",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "graph",
                "path": "automation/graph.json"
              }
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "index.json"), manifestJson);

            Directory.CreateDirectory(Path.Combine(tempDir, "automation"));
            string graphJson = """
            {
              "formatVersion": "0.1",
              "id": "main_graph",
              "nodes": [
                {
                  "id": "step1",
                  "kind": "action",
                  "service": {
                    "serviceId": "Acme.Pdf",
                    "actionId": "Extract"
                  }
                }
              ]
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "automation", "graph.json"), graphJson);

            var options = new PackageValidationOptions
            {
                RequireFullManifest = true,
                ValidateReferencedFilesExist = true,
                ValidateGraphDocuments = true
            };

            var result = await _packageService.ValidateWorkspaceAsync(tempDir, options);

            Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.ToString())));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task PackageValidation_WithInvalidGraph_SurfacesGraphDiagnostics()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GraphIntegration_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.InvalidGraphPackage",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "graph",
                "path": "automation/graph.json"
              }
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "index.json"), manifestJson);

            Directory.CreateDirectory(Path.Combine(tempDir, "automation"));
            // Missing required service on action node
            string badGraphJson = """
            {
              "formatVersion": "0.1",
              "id": "bad_graph",
              "nodes": [
                {
                  "id": "bad_node",
                  "kind": "action"
                }
              ]
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "automation", "graph.json"), badGraphJson);

            var options = new PackageValidationOptions
            {
                RequireFullManifest = true,
                ValidateReferencedFilesExist = true,
                ValidateGraphDocuments = true
            };

            var result = await _packageService.ValidateWorkspaceAsync(tempDir, options);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphServiceReference);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task LoadGraphFromArchiveAsync_ValidArchive_LoadsGraphDocument()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GraphArchive_" + Guid.NewGuid().ToString("N"));
        string zipPath = Path.Combine(Path.GetTempPath(), "GraphArchive_" + Guid.NewGuid().ToString("N") + ".zip");
        Directory.CreateDirectory(tempDir);

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.GraphArchiveTest",
              "version": "1.0.0",
              "entrypoint": "automation/graph.json"
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "index.json"), manifestJson);

            Directory.CreateDirectory(Path.Combine(tempDir, "automation"));
            string graphJson = """
            {
              "formatVersion": "0.1",
              "id": "archive_graph",
              "name": "Archive Graph Test",
              "nodes": [
                {
                  "id": "step1",
                  "kind": "action",
                  "service": {
                    "serviceId": "Acme.TestService",
                    "actionId": "Run"
                  }
                }
              ]
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "automation", "graph.json"), graphJson);

            await _packageService.BuildFromDirectoryAsync(tempDir, zipPath);

            var (graph, diags) = await _packageService.LoadGraphFromArchiveAsync(zipPath, "automation/graph.json");

            Assert.True(diags.IsValid, string.Join("; ", diags.Diagnostics.Select(d => d.ToString())));
            Assert.NotNull(graph);
            Assert.Equal("archive_graph", graph.Id);
            Assert.Equal("Archive Graph Test", graph.Name);
            Assert.Single(graph.Nodes);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task LoadGraphFromWorkspaceAsync_ValidWorkspace_LoadsGraphDocument()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GraphWorkspace_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            Directory.CreateDirectory(Path.Combine(tempDir, "automation"));
            string graphJson = """
            {
              "formatVersion": "0.1",
              "id": "workspace_graph",
              "nodes": [
                {
                  "id": "n1",
                  "kind": "return"
                }
              ]
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(tempDir, "automation", "graph.json"), graphJson);

            var (graph, diags) = await _packageService.LoadGraphFromWorkspaceAsync(tempDir, "automation/graph.json");

            Assert.True(diags.IsValid);
            Assert.NotNull(graph);
            Assert.Equal("workspace_graph", graph.Id);
            Assert.Single(graph.Nodes);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}

