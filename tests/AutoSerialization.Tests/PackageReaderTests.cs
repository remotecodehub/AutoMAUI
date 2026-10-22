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
}
