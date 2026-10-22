using System.IO.Compression;
using AutoCore;
using NSubstitute;

namespace AutoSerialization.Tests;

public class PackageExtractorTests : IDisposable
{
    private readonly string _destDir;

    public PackageExtractorTests()
    {
        _destDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Extract_" + Guid.NewGuid());
        Directory.CreateDirectory(_destDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_destDir))
            {
                Directory.Delete(_destDir, recursive: true);
            }
        }
        catch
        {
            // Best effort
        }
    }

    [Fact]
    public async Task ExtractAsync_ValidPackage_ExtractsAllFiles()
    {
        var entries = new Dictionary<string, string>
        {
            ["automation/graph.json"] = "{\"nodes\":[]}",
            ["README.md"] = "# Extracted"
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var extractor = new AutomationPackageExtractor();
        await extractor.ExtractAsync(stream, _destDir);

        Assert.True(File.Exists(Path.Combine(_destDir, "index.json")));
        Assert.True(File.Exists(Path.Combine(_destDir, "automation", "graph.json")));
        Assert.True(File.Exists(Path.Combine(_destDir, "README.md")));

        string extractedIndex = await File.ReadAllTextAsync(Path.Combine(_destDir, "index.json"));
        Assert.Contains("\"formatVersion\": \"0.1\"", extractedIndex);
    }

    [Fact]
    public async Task ExtractAsync_InvalidPackage_RejectsExtractionBeforeWriting()
    {
        // Archive without index.json
        var entries = new Dictionary<string, string>
        {
            ["README.md"] = "No manifest"
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var extractor = new AutomationPackageExtractor();

        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.MissingIndexJson);
        Assert.False(File.Exists(Path.Combine(_destDir, "README.md")));
    }

    [Fact]
    public async Task ExtractAsync_ZipSlipTraversalAttempt_RejectsExtraction()
    {
        // Construct archive with traversal attempt
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("../evil.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("malicious content");
        });

        var extractor = new AutomationPackageExtractor();

        // Validation rejects traversal entry
        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.UnsafePathTraversal);

        string outsideFile = Path.Combine(Path.GetDirectoryName(_destDir)!, "evil.txt");
        Assert.False(File.Exists(outsideFile));
    }

    [Fact]
    public async Task ExtractAsync_PreValidationCallsValidator_WithNSubstitute()
    {
        var mockValidator = Substitute.For<IAutomationPackageValidator>();
        var failedResult = PackageValidationResult.Failure(
            DiagnosticCodes.InvalidIndexJson,
            "Mocked: Invalid JSON in manifest.");

        mockValidator.ValidateArchiveAsync(
            Arg.Any<Stream>(),
            Arg.Any<PackageValidationOptions?>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(failedResult));

        var extractor = new AutomationPackageExtractor(mockValidator);
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
        await mockValidator.Received(1).ValidateArchiveAsync(
            Arg.Any<Stream>(),
            Arg.Any<PackageValidationOptions?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExtractAsync_FileAlreadyExists_ThrowsWhenOverwriteIsFalse()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        // Pre-create index.json in dest dir
        File.WriteAllText(Path.Combine(_destDir, "index.json"), "existing content");

        var extractor = new AutomationPackageExtractor();
        var options = new PackageExtractionOptions { OverwriteExisting = false };

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir, options);
        });
    }

    [Fact]
    public async Task ExtractAsync_FileAlreadyExists_OverwritesWhenOverwriteIsTrue()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        // Pre-create index.json with old content
        File.WriteAllText(Path.Combine(_destDir, "index.json"), "old content");

        var extractor = new AutomationPackageExtractor();
        var options = new PackageExtractionOptions { OverwriteExisting = true };

        await extractor.ExtractAsync(stream, _destDir, options);

        string updated = await File.ReadAllTextAsync(Path.Combine(_destDir, "index.json"));
        Assert.Contains("\"formatVersion\": \"0.1\"", updated);
    }
}

