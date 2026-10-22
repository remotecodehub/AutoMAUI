namespace AutoSerialization.Tests;

public class PackageReaderTests
{
    private readonly AutomationPackageReader _reader = new();

    [Fact]
    public async Task InspectAsync_ValidPackage_ReturnsExpectedMetadata()
    {
        var additional = new Dictionary<string, string>
        {
            ["automation/graph.json"] = "{}",
            ["README.md"] = "# Readme"
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(formatVersion: "0.1", additionalEntries: additional);

        var metadata = await _reader.InspectAsync(stream);

        Assert.Equal("0.1", metadata.FormatVersion);
        Assert.NotNull(metadata.IndexJsonRaw);
        Assert.Contains("\"formatVersion\": \"0.1\"", metadata.IndexJsonRaw);
        Assert.Equal(3, metadata.EntryCount);
        Assert.True(metadata.TotalCompressedBytes > 0);
        Assert.True(metadata.TotalUncompressedBytes > 0);

        var indexEntry = Assert.Single(metadata.Entries, e => e.Path == "index.json");
        Assert.False(indexEntry.IsDirectory);
        Assert.True(indexEntry.UncompressedBytes > 0);
    }

    [Fact]
    public async Task InspectAsync_NonJsonIndexJson_ReturnsNullFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = "not json content"
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var metadata = await _reader.InspectAsync(stream);

        Assert.Null(metadata.FormatVersion);
        Assert.Equal("not json content", metadata.IndexJsonRaw);
        Assert.Equal(1, metadata.EntryCount);
    }

    [Fact]
    public async Task InspectAsync_FromFilePath_InspectsSuccessfully()
    {
        string zipPath = Path.Combine(Path.GetTempPath(), "InspectFile_" + Guid.NewGuid() + ".zip");
        try
        {
            await using (var fs = File.Create(zipPath))
            {
                await using var stream = TestArchiveHelper.CreateValidArchiveStream();
                await stream.CopyToAsync(fs);
            }

            var metadata = await _reader.InspectAsync(zipPath);
            Assert.Equal("0.1", metadata.FormatVersion);
            Assert.Equal(1, metadata.EntryCount);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task InspectAsync_NonExistentFile_ThrowsFileNotFoundException()
    {
        string fake = Path.Combine(Path.GetTempPath(), "FakeInspect_" + Guid.NewGuid() + ".zip");
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await _reader.InspectAsync(fake);
        });
    }

    [Fact]
    public async Task InspectAsync_WithDirectoryEntries_DetectsIsDirectory()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            archive.CreateEntry("dir/");
        });

        var metadata = await _reader.InspectAsync(stream);
        Assert.Equal(2, metadata.EntryCount);
        Assert.Contains(metadata.Entries, e => e.Path == "dir/" && e.IsDirectory);
    }

    [Fact]
    public async Task InspectAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await _reader.InspectAsync(stream, cancellationToken: cts.Token);
        });
    }

    [Fact]
    public async Task InspectAsync_WithFullManifest_PopulatesManifestProperty()
    {
        string fullManifestJson = """
        {
          "formatVersion": "0.1",
          "id": "Acme.FullPackage",
          "version": "1.2.3",
          "name": "Full Package"
        }
        """;
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = fullManifestJson
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var metadata = await _reader.InspectAsync(stream);

        Assert.Equal("0.1", metadata.FormatVersion);
        Assert.NotNull(metadata.Manifest);
        Assert.Equal("Acme.FullPackage", metadata.Manifest.Id);
        Assert.Equal("1.2.3", metadata.Manifest.Version);
        Assert.Equal("Full Package", metadata.Manifest.Name);
    }
}
