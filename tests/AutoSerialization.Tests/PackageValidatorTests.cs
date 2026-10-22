using System.IO.Compression;
using System.Text;
using AutoCore;
using NSubstitute;

namespace AutoSerialization.Tests;

public class PackageValidatorTests
{
    private readonly AutomationPackageValidator _validator = new();

    [Fact]
    public async Task ValidateArchiveAsync_ValidMinimalArchive_Succeeds()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task ValidateArchiveAsync_ValidRepresentativeArchive_Succeeds()
    {
        var entries = new Dictionary<string, string>
        {
            ["automation/graph.json"] = "{}",
            ["automation/scripts/main.cs"] = "// script",
            ["assets/sample.txt"] = "data",
            ["config/appsettings.json"] = "{}",
            ["README.md"] = "# Test automation"
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task ValidateArchiveAsync_NonExistentFile_ReturnsArchiveNotFound()
    {
        string nonExistentPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");

        var result = await _validator.ValidateArchiveAsync(nonExistentPath);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.ArchiveNotFound, error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public async Task ValidateArchiveAsync_EmptyFile_ReturnsArchiveEmpty()
    {
        string tempFile = Path.GetTempFileName();
        try
        {
            var result = await _validator.ValidateArchiveAsync(tempFile);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ArchiveEmpty);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task ValidateArchiveAsync_ArchiveWithZeroEntries_ReturnsArchiveEmpty()
    {
        await using var stream = TestArchiveHelper.CreateArchiveStream(new Dictionary<string, string>());

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ArchiveEmpty);
    }

    [Fact]
    public async Task ValidateArchiveAsync_CorruptedArchive_ReturnsArchiveUnreadable()
    {
        byte[] corruptedBytes = Encoding.UTF8.GetBytes("not a zip archive content at all");
        await using var stream = new MemoryStream(corruptedBytes);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ArchiveUnreadable);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MissingIndexJson_ReturnsMissingIndexJson()
    {
        var entries = new Dictionary<string, string>
        {
            ["README.md"] = "No index.json here"
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.MissingIndexJson, error.Code);
    }

    [Fact]
    public async Task ValidateArchiveAsync_CasedIndexJson_ReturnsMissingIndexJsonWithDiagnostic()
    {
        var entries = new Dictionary<string, string>
        {
            ["Index.json"] = """{ "formatVersion": "0.1" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.MissingIndexJson, error.Code);
        Assert.Contains("Index.json", error.Message);
    }

    [Fact]
    public async Task ValidateArchiveAsync_EmptyIndexJson_ReturnsInvalidIndexJson()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = ""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MalformedJsonInIndexJson_ReturnsInvalidIndexJson()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = "{ malformed json"
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("\"string\"")]
    [InlineData("true")]
    public async Task ValidateArchiveAsync_IndexJsonNotAnObject_ReturnsInvalidIndexJsonShape(string content)
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = content
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJsonShape);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MissingFormatVersion_ReturnsMissingFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "name": "Test" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingFormatVersion);
    }

    [Fact]
    public async Task ValidateArchiveAsync_NonStringFormatVersion_ReturnsInvalidIndexJson()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": 1 }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
    }

    [Fact]
    public async Task ValidateArchiveAsync_EmptyFormatVersion_ReturnsMissingFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": "   " }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingFormatVersion);
    }

    [Fact]
    public async Task ValidateArchiveAsync_UnsupportedFormatVersion_ReturnsUnsupportedFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": "99.0" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, error.Code);
        Assert.Contains("99.0", error.Message);
    }

    [Fact]
    public async Task ValidateArchiveAsync_DuplicateEntryPaths_ReturnsDuplicateEntryPath()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("file.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("one");

            var e3 = archive.CreateEntry("file.txt");
            using (var w3 = new StreamWriter(e3.Open())) w3.Write("two");
        });

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateEntryPath);
    }

    [Fact]
    public async Task ValidateArchiveAsync_CaseInsensitiveDuplicatePaths_ReturnsDuplicateEntryPath()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("README.md");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("one");

            var e3 = archive.CreateEntry("readme.md");
            using (var w3 = new StreamWriter(e3.Open())) w3.Write("two");
        });

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateEntryPath);
    }

    [Fact]
    public async Task ValidateArchiveAsync_FileDirectoryConflict_ReturnsFileDirectoryConflict()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            // Entry named "automation" as a file
            var e2 = archive.CreateEntry("automation");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("file content");

            // Child entry under "automation/"
            var e3 = archive.CreateEntry("automation/graph.json");
            using (var w3 = new StreamWriter(e3.Open())) w3.Write("{}");
        });

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.FileDirectoryConflict);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MaxEntryCountExceeded_ReturnsMaxEntryCountExceeded()
    {
        var options = new PackageValidationOptions { MaxEntryCount = 2 };
        var entries = new Dictionary<string, string>
        {
            ["file1.txt"] = "1",
            ["file2.txt"] = "2",
            ["file3.txt"] = "3"
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MaxEntryCountExceeded);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MaxSingleFileSizeExceeded_ReturnsMaxSingleFileSizeExceeded()
    {
        var options = new PackageValidationOptions { MaxSingleFileSize = 10 };
        var entries = new Dictionary<string, string>
        {
            ["large.txt"] = "This content is longer than ten bytes."
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MaxSingleFileSizeExceeded);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MaxTotalUncompressedSizeExceeded_ReturnsMaxTotalUncompressedSizeExceeded()
    {
        var options = new PackageValidationOptions { MaxTotalUncompressedSize = 30 };
        var entries = new Dictionary<string, string>
        {
            ["file1.txt"] = "12345678901234567890",
            ["file2.txt"] = "12345678901234567890"
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MaxTotalUncompressedSizeExceeded);
    }

    [Fact]
    public async Task ValidateArchiveAsync_SuspiciousDecompressionRatio_ReturnsMaxDecompressionRatioExceeded()
    {
        var options = new PackageValidationOptions
        {
            MaxDecompressionRatio = 10.0,
            DecompressionRatioThresholdBytes = 100 // low threshold for testing
        };

        // Create repetitive highly compressible data
        string repeated = new string('A', 5000);
        var entries = new Dictionary<string, string>
        {
            ["repetitive.txt"] = repeated
        };
        await using var stream = TestArchiveHelper.CreateValidArchiveStream(additionalEntries: entries);

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MaxDecompressionRatioExceeded);
    }

    [Fact]
    public async Task ValidateArchiveAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await _validator.ValidateArchiveAsync(stream, cancellationToken: cts.Token);
        });
    }

    [Fact]
    public async Task ValidateArchiveAsync_UnreadableStream_ReturnsArchiveUnreadable()
    {
        var mockStream = NSubstitute.Substitute.For<Stream>();
        mockStream.CanRead.Returns(false);

        var result = await _validator.ValidateArchiveAsync(mockStream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ArchiveUnreadable);
    }

    [Fact]
    public async Task ValidateArchiveAsync_WithDirectoryEntries_ValidatesSuccessfully()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            archive.CreateEntry("automation/");
            var e2 = archive.CreateEntry("automation/graph.json");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("{}");
        });

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task ValidateArchiveAsync_DirectoryConflictsWithExistingFile_ReturnsFileDirectoryConflict()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("folder");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("file content");

            archive.CreateEntry("folder/");
        });

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.FileDirectoryConflict);
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_NonExistentDirectory_ReturnsArchiveNotFound()
    {
        string nonExistent = Path.Combine(Path.GetTempPath(), "NonExistent_" + Guid.NewGuid());

        var result = await _validator.ValidateWorkspaceAsync(nonExistent);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ArchiveNotFound);
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_ValidWorkspace_ReturnsValid()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsValid_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "0.1" }""");
            await File.WriteAllTextAsync(Path.Combine(ws, "README.md"), "# Valid");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.True(result.IsValid);
            Assert.Empty(result.Errors);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_MissingIndexJson_ReturnsMissingIndexJson()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsNoIndex_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "README.md"), "# No index");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingIndexJson);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_CasedIndexJson_ReturnsMissingIndexJson()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsCasedIndex_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "Index.json"), """{ "formatVersion": "0.1" }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingIndexJson);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_EmptyIndexJson_ReturnsInvalidIndexJson()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsEmptyIndex_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), "");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_MalformedJson_ReturnsInvalidIndexJson()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsMalformedIndex_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), "{ invalid json");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_RootNotObject_ReturnsInvalidIndexJsonShape()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsArrayRoot_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), "[]");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJsonShape);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_MissingFormatVersion_ReturnsMissingFormatVersion()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsNoVersion_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "name": "test" }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingFormatVersion);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_NonStringFormatVersion_ReturnsInvalidIndexJson()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsNumVersion_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": 1 }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_EmptyFormatVersion_ReturnsMissingFormatVersion()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsBlankVersion_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "   " }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingFormatVersion);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_UnsupportedFormatVersion_ReturnsUnsupportedFormatVersion()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsBadVersion_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "99.0" }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.UnsupportedFormatVersion);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsCancel_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "0.1" }""");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await _validator.ValidateWorkspaceAsync(ws, cancellationToken: cts.Token);
            });
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateArchiveAsync_OlderFormatVersion_ReturnsUnsupportedOlderFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": "0.0" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, error.Code);
        Assert.Contains("0.0", error.Message);
        Assert.Contains("index.json", error.Path);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.1.0")]
    [InlineData("-1.0")]
    [InlineData("01.1")]
    public async Task ValidateArchiveAsync_MalformedFormatVersion_ReturnsInvalidFormatVersion(string malformed)
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = $$"""{ "formatVersion": "{{malformed}}" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersion, error.Code);
        Assert.Contains(malformed, error.Message);
    }

    [Fact]
    public async Task ValidateArchiveAsync_SupportedVersionWithWhitespace_Succeeds()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": " 0.1 " }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task ValidateArchiveAsync_StructurallyInvalidDocument_WithSupportedVersion_FailsStructuralValidation()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """[ { "formatVersion": "0.1" } ]"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJsonShape);
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_OlderFormatVersion_ReturnsUnsupportedOlderFormatVersion()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsOlderVer_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "0.0" }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            var error = Assert.Single(result.Errors);
            Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, error.Code);
            Assert.Contains("0.0", error.Message);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.1.0")]
    [InlineData("-1.0")]
    public async Task ValidateWorkspaceAsync_MalformedFormatVersion_ReturnsInvalidFormatVersion(string malformed)
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsMalVer_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), $$"""{ "formatVersion": "{{malformed}}" }""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            var error = Assert.Single(result.Errors);
            Assert.Equal(DiagnosticCodes.InvalidFormatVersion, error.Code);
            Assert.Contains(malformed, error.Message);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_StructurallyInvalidDocument_WithSupportedVersion_Fails()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsArrayDoc_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """[ { "formatVersion": "0.1" } ]""");

            var result = await _validator.ValidateWorkspaceAsync(ws);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJsonShape);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateArchiveAsync_IntermediateFormatVersion_ReturnsUnsupportedIntermediateFormatVersion()
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = """{ "formatVersion": "0.2" }"""
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);
        var options = new PackageValidationOptions
        {
            SupportedVersions = new HashSet<string> { "0.1", "0.3" }
        };

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.UnsupportedIntermediateFormatVersion, error.Code);
        Assert.Contains("0.2", error.Message);
        Assert.Contains("0.1, 0.3", error.Message);
    }

    [Fact]
    public async Task ValidateArchiveAsync_InvalidConfiguration_ReturnsInvalidFormatVersionConfiguration()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();
        var options = new PackageValidationOptions
        {
            SupportedVersions = new HashSet<string>()
        };

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, error.Code);
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_IntermediateFormatVersion_ReturnsUnsupportedIntermediateFormatVersion()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsInterVer_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "0.2" }""");
            var options = new PackageValidationOptions
            {
                SupportedVersions = new HashSet<string> { "0.1", "0.3" }
            };

            var result = await _validator.ValidateWorkspaceAsync(ws, options);

            Assert.False(result.IsValid);
            var error = Assert.Single(result.Errors);
            Assert.Equal(DiagnosticCodes.UnsupportedIntermediateFormatVersion, error.Code);
            Assert.Contains("0.2", error.Message);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateWorkspaceAsync_InvalidConfiguration_ReturnsInvalidFormatVersionConfiguration()
    {
        string ws = Path.Combine(Path.GetTempPath(), "WsInvalidCfg_" + Guid.NewGuid());
        Directory.CreateDirectory(ws);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(ws, "index.json"), """{ "formatVersion": "0.1" }""");
            var options = new PackageValidationOptions
            {
                SupportedVersions = new HashSet<string> { "invalid.version" }
            };

            var result = await _validator.ValidateWorkspaceAsync(ws, options);

            Assert.False(result.IsValid);
            var error = Assert.Single(result.Errors);
            Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, error.Code);
        }
        finally
        {
            Directory.Delete(ws, true);
        }
    }

    [Fact]
    public async Task ValidateArchiveAsync_WithFullValidManifest_Succeeds()
    {
        string fullManifest = """
        {
          "formatVersion": "0.1",
          "id": "MyCompany.Automation",
          "version": "1.0.0",
          "name": "My Automation",
          "entrypoint": {
            "kind": "graph",
            "path": "automation/graph.json"
          },
          "dependencies": [
            {
              "id": "MyCompany.Plugin",
              "version": "1.0.0"
            }
          ],
          "secrets": [
            {
              "name": "ApiKey",
              "required": true
            }
          ],
          "assets": [
            {
              "name": "Template",
              "path": "assets/template.docx"
            }
          ]
        }
        """;

        var entries = new Dictionary<string, string>
        {
            ["index.json"] = fullManifest,
            ["automation/graph.json"] = "{}",
            ["assets/template.docx"] = "binary data"
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task ValidateArchiveAsync_WithMissingEntrypointFile_ReturnsEntrypointNotFound()
    {
        string manifestWithMissingEntrypoint = """
        {
          "formatVersion": "0.1",
          "id": "MyCompany.Automation",
          "version": "1.0.0",
          "entrypoint": {
            "kind": "graph",
            "path": "automation/missing_graph.json"
          }
        }
        """;

        var entries = new Dictionary<string, string>
        {
            ["index.json"] = manifestWithMissingEntrypoint
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);
    }

    [Fact]
    public async Task ValidateArchiveAsync_WithMissingAssetFile_ReturnsAssetNotFound()
    {
        string manifestWithMissingAsset = """
        {
          "formatVersion": "0.1",
          "id": "MyCompany.Automation",
          "version": "1.0.0",
          "assets": [
            {
              "name": "MissingAsset",
              "path": "assets/does_not_exist.pdf"
            }
          ]
        }
        """;

        var entries = new Dictionary<string, string>
        {
            ["index.json"] = manifestWithMissingAsset
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.AssetNotFound);
    }

    [Fact]
    public async Task ValidateArchiveAsync_WithSecretValue_ReturnsSecretValueNotAllowed()
    {
        string manifestWithSecretValue = """
        {
          "formatVersion": "0.1",
          "id": "MyCompany.Automation",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "ApiKey",
              "value": "illegal_stored_secret"
            }
          ]
        }
        """;

        var entries = new Dictionary<string, string>
        {
            ["index.json"] = manifestWithSecretValue
        };
        await using var stream = TestArchiveHelper.CreateArchiveStream(entries);

        var result = await _validator.ValidateArchiveAsync(stream);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public async Task ValidateArchiveAsync_MissingIdentity_WhenRequireFullManifest_ReturnsMissingPackageIdentity()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();
        var options = new PackageValidationOptions
        {
            RequireFullManifest = true
        };

        var result = await _validator.ValidateArchiveAsync(stream, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingPackageIdentity);
    }

    [Fact]
    public async Task ValidateManifestAsync_ValidContent_Succeeds()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "Company.Test",
          "version": "1.0.0"
        }
        """;

        var result = await _validator.ValidateManifestAsync(json);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateManifestAsync_InvalidContent_ReturnsErrors()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "Company.Test",
          "version": "1.0.0",
          "dependencies": [
            {
              "id": "AutoPackages.Abstractions",
              "version": "0.1.0"
            }
          ]
        }
        """;

        var result = await _validator.ValidateManifestAsync(json);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SdkReferencedAsServiceDependency);
    }
}
