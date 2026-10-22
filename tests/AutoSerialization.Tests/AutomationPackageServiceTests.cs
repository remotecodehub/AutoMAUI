using AutoCore;

namespace AutoSerialization.Tests;

public class AutomationPackageServiceTests : IDisposable
{
    private readonly string _testWorkspaceDir;
    private readonly string _testZipPath;
    private readonly string _testExtractDir;

    public AutomationPackageServiceTests()
    {
        string id = Guid.NewGuid().ToString();
        _testWorkspaceDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Svc_Ws_" + id);
        _testZipPath = Path.Combine(Path.GetTempPath(), "AutoMAUI_Svc_" + id + ".zip");
        _testExtractDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Svc_Ext_" + id);

        Directory.CreateDirectory(_testWorkspaceDir);
        Directory.CreateDirectory(_testExtractDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testWorkspaceDir)) Directory.Delete(_testWorkspaceDir, true);
            if (Directory.Exists(_testExtractDir)) Directory.Delete(_testExtractDir, true);
            if (File.Exists(_testZipPath)) File.Delete(_testZipPath);
        }
        catch
        {
            // Best effort
        }
    }

    [Fact]
    public async Task Service_EndToEndLifecycle_BuildValidateInspectExtract()
    {
        // 1. Prepare workspace
        await File.WriteAllTextAsync(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");
        string autoDir = Path.Combine(_testWorkspaceDir, "automation");
        Directory.CreateDirectory(autoDir);
        await File.WriteAllTextAsync(Path.Combine(autoDir, "graph.json"), "{\"nodes\": []}");

        var service = new AutomationPackageService();

        // 2. Validate workspace
        var wsValidation = await service.ValidateWorkspaceAsync(_testWorkspaceDir);
        Assert.True(wsValidation.IsValid);

        // 3. Build archive
        await service.BuildFromDirectoryAsync(_testWorkspaceDir, _testZipPath);
        Assert.True(File.Exists(_testZipPath));

        // 4. Validate archive
        var zipValidation = await service.ValidateArchiveAsync(_testZipPath);
        Assert.True(zipValidation.IsValid);

        // 5. Inspect archive
        var metadata = await service.InspectAsync(_testZipPath);
        Assert.Equal("0.1", metadata.FormatVersion);
        Assert.Equal(2, metadata.EntryCount);

        // 6. Extract archive
        await service.ExtractAsync(_testZipPath, _testExtractDir);
        Assert.True(File.Exists(Path.Combine(_testExtractDir, "index.json")));
        Assert.True(File.Exists(Path.Combine(_testExtractDir, "automation", "graph.json")));
    }

    [Fact]
    public async Task Service_StreamLifecycle_BuildValidateInspectExtract()
    {
        await File.WriteAllTextAsync(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");
        await File.WriteAllTextAsync(Path.Combine(_testWorkspaceDir, "README.md"), "# Streams");

        var service = new AutomationPackageService();

        // Build to stream
        using var memoryStream = new MemoryStream();
        await service.BuildFromDirectoryAsync(_testWorkspaceDir, memoryStream);
        Assert.True(memoryStream.Length > 0);

        // Validate stream
        memoryStream.Position = 0;
        var validation = await service.ValidateArchiveAsync(memoryStream);
        Assert.True(validation.IsValid);

        // Inspect stream
        memoryStream.Position = 0;
        var metadata = await service.InspectAsync(memoryStream);
        Assert.Equal("0.1", metadata.FormatVersion);
        Assert.Equal(2, metadata.EntryCount);

        // Extract from stream
        memoryStream.Position = 0;
        await service.ExtractAsync(memoryStream, _testExtractDir);
        Assert.True(File.Exists(Path.Combine(_testExtractDir, "index.json")));
        Assert.True(File.Exists(Path.Combine(_testExtractDir, "README.md")));
    }

    [Fact]
    public async Task Service_ValidateManifestAsync_ValidatesManifestCorrectly()
    {
        var service = new AutomationPackageService();
        string manifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Service.Test",
          "version": "1.0.0"
        }
        """;

        var result = await service.ValidateManifestAsync(manifestJson);

        Assert.True(result.IsValid);
    }
}
