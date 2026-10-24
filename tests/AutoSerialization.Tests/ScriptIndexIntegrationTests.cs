using System.IO.Compression;
using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class ScriptIndexIntegrationTests
{
    private readonly AutomationPackageService _packageService = new();

    [Fact]
    public async Task Manifest_WithScriptEntrypoint_ValidatesSuccessfully()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.ScriptedAutomation",
          "version": "1.0.0",
          "entrypoint": {
            "kind": "script",
            "path": "automation/scripts/main.json",
            "description": "Primary automation script entrypoint"
          }
        }
        """;

        var result = await _packageService.ValidateManifestAsync(manifestJson);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task Manifest_WithScriptShorthandEntrypoint_InfersScriptKind()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.ShorthandAutomation",
          "version": "1.0.0",
          "entrypoint": "automation/scripts/workflow.json"
        }
        """;

        var manifest = AutomationManifestSerializer.Deserialize(manifestJson);

        Assert.NotNull(manifest.Entrypoint);
        Assert.Equal("script", manifest.Entrypoint.Kind);
        Assert.Equal("automation/scripts/workflow.json", manifest.Entrypoint.Path);

        var result = await _packageService.ValidateManifestAsync(manifestJson);
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Manifest_ReferencingNonExistentScript_InWorkspace_ReportsEntrypointNotFound()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ScriptIntegration_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.MissingScript",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "script",
                "path": "automation/scripts/missing.json"
              }
            }
            """;
            File.WriteAllText(Path.Combine(tempDir, "index.json"), manifestJson);

            var result = await _packageService.ValidateWorkspaceAsync(tempDir);

            Assert.False(result.IsValid);
            Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.EntrypointNotFound);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Manifest_WithUnsafeScriptEntrypointPath_ReportsInvalidEntrypointPath()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.UnsafeScript",
          "version": "1.0.0",
          "entrypoint": {
            "kind": "script",
            "path": "../../system/evil.json"
          }
        }
        """;

        var result = await _packageService.ValidateManifestAsync(manifestJson);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.InvalidEntrypointPath);
    }

    [Fact]
    public async Task LoadScriptFromWorkspace_ValidScript_LoadsSuccessfully()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ScriptWorkspace_" + Guid.NewGuid().ToString("N"));
        string scriptsDir = Path.Combine(tempDir, "automation", "scripts");
        Directory.CreateDirectory(scriptsDir);

        try
        {
            string scriptJson = """
            {
              "formatVersion": "0.1",
              "id": "workspace_script",
              "nodes": [
                {
                  "id": "step1",
                  "kind": "action",
                  "service": {
                    "serviceId": "Acme.Service",
                    "actionId": "Run"
                  }
                }
              ]
            }
            """;
            string scriptPath = Path.Combine(scriptsDir, "workflow.json");
            File.WriteAllText(scriptPath, scriptJson);

            var (script, diags) = await _packageService.LoadScriptFromWorkspaceAsync(
                tempDir,
                "automation/scripts/workflow.json");

            Assert.NotNull(script);
            Assert.True(diags.IsValid);
            Assert.Equal("workspace_script", script.Id);
            Assert.Single(script.Nodes);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task LoadScriptFromArchive_ValidScript_LoadsSuccessfully()
    {
        string zipPath = Path.Combine(Path.GetTempPath(), "ScriptArchive_" + Guid.NewGuid().ToString("N") + ".zip");

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.ZipScript",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "script",
                "path": "automation/scripts/run.json"
              }
            }
            """;

            string scriptJson = """
            {
              "formatVersion": "0.1",
              "id": "archived_script",
              "nodes": [
                {
                  "id": "init",
                  "kind": "action",
                  "service": {
                    "serviceId": "Acme.InitService",
                    "actionId": "Execute"
                  }
                }
              ]
            }
            """;

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var indexEntry = zip.CreateEntry("index.json");
                using (var writer = new StreamWriter(indexEntry.Open()))
                {
                    writer.Write(manifestJson);
                }

                var scriptEntry = zip.CreateEntry("automation/scripts/run.json");
                using (var writer = new StreamWriter(scriptEntry.Open()))
                {
                    writer.Write(scriptJson);
                }
            }

            var (script, diags) = await _packageService.LoadScriptFromArchiveAsync(
                zipPath,
                "automation/scripts/run.json");

            Assert.NotNull(script);
            Assert.True(diags.IsValid);
            Assert.Equal("archived_script", script.Id);
            Assert.Single(script.Nodes);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task PackageValidation_WithValidateScriptDocuments_FlagsMalformedScriptInArchive()
    {
        string zipPath = Path.Combine(Path.GetTempPath(), "InvalidScriptArchive_" + Guid.NewGuid().ToString("N") + ".zip");

        try
        {
            string manifestJson = """
            {
              "formatVersion": "0.1",
              "id": "Acme.InvalidScriptPkg",
              "version": "1.0.0",
              "entrypoint": {
                "kind": "script",
                "path": "automation/scripts/bad.json"
              }
            }
            """;

            // Script contains missing node reference: next points to non-existent node
            string badScriptJson = """
            {
              "formatVersion": "0.1",
              "id": "bad_script",
              "nodes": [
                {
                  "id": "step1",
                  "kind": "action",
                  "service": "Acme/Work",
                  "next": "ghost_next_node"
                }
              ]
            }
            """;

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var indexEntry = zip.CreateEntry("index.json");
                using (var writer = new StreamWriter(indexEntry.Open()))
                {
                    writer.Write(manifestJson);
                }

                var scriptEntry = zip.CreateEntry("automation/scripts/bad.json");
                using (var writer = new StreamWriter(scriptEntry.Open()))
                {
                    writer.Write(badScriptJson);
                }
            }

            var options = new PackageValidationOptions
            {
                ValidateScriptDocuments = true
            };

            var result = await _packageService.ValidateArchiveAsync(zipPath, options);

            Assert.False(result.IsValid);
            Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task MultipleEntrypoints_GraphAndScript_CoexistCleanly()
    {
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.DualEntrypoint",
          "version": "1.0.0",
          "entrypoint": {
            "kind": "graph",
            "path": "automation/graph.json"
          },
          "entrypoints": [
            {
              "kind": "script",
              "path": "automation/scripts/secondary.json",
              "id": "secondary_script"
            }
          ]
        }
        """;

        var manifest = AutomationManifestSerializer.Deserialize(manifestJson);

        Assert.Equal("graph", manifest.Entrypoint!.Kind);
        Assert.Single(manifest.Entrypoints!);
        Assert.Equal("script", manifest.Entrypoints![0].Kind);
        Assert.Equal("secondary_script", manifest.Entrypoints![0].Id);

        var result = await _packageService.ValidateManifestAsync(manifestJson);
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateScriptAsync_DirectCall_ValidatesSuccessfully()
    {
        string scriptJson = """
        {
          "formatVersion": "0.1",
          "id": "direct_script",
          "nodes": [
            {
              "id": "n1",
              "kind": "action",
              "service": "A/B"
            }
          ]
        }
        """;

        var result = await _packageService.ValidateScriptAsync(scriptJson);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }
}

