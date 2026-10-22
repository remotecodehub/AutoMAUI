using System.Diagnostics;
using System.IO.Compression;
using AutoCore;
using NSubstitute;

namespace AutoSerialization.Tests;

public class PackageExtractorTests : IDisposable
{
    private readonly string _destDir;
    private readonly List<string> _extraCleanupDirs = new();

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

        foreach (var extraDir in _extraCleanupDirs)
        {
            try
            {
                if (Directory.Exists(extraDir))
                {
                    Directory.Delete(extraDir, recursive: true);
                }
            }
            catch
            {
                // Best effort
            }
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

    [Fact]
    public async Task ExtractAsync_FromFilePath_ExtractsSuccessfully()
    {
        string zipPath = Path.Combine(Path.GetTempPath(), "ExtractFile_" + Guid.NewGuid() + ".zip");
        try
        {
            await using (var fs = File.Create(zipPath))
            {
                await using var stream = TestArchiveHelper.CreateValidArchiveStream();
                await stream.CopyToAsync(fs);
            }

            var extractor = new AutomationPackageExtractor();
            await extractor.ExtractAsync(zipPath, _destDir);

            Assert.True(File.Exists(Path.Combine(_destDir, "index.json")));
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task ExtractAsync_NonExistentZipPath_ThrowsFileNotFoundException()
    {
        string fakeZip = Path.Combine(Path.GetTempPath(), "Fake_" + Guid.NewGuid() + ".zip");
        var extractor = new AutomationPackageExtractor();

        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await extractor.ExtractAsync(fakeZip, _destDir);
        });
    }

    [Fact]
    public async Task ExtractAsync_WithExplicitDirectoryEntries_ExtractsSuccessfully()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            archive.CreateEntry("subfolder/");
            var e2 = archive.CreateEntry("subfolder/file.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("nested content");
        });

        var extractor = new AutomationPackageExtractor();
        await extractor.ExtractAsync(stream, _destDir);

        Assert.True(File.Exists(Path.Combine(_destDir, "index.json")));
        Assert.True(File.Exists(Path.Combine(_destDir, "subfolder", "file.txt")));
    }

    [Fact]
    public async Task ExtractAsync_CancellationRequested_ThrowsOperationCanceledExceptionAndCleansUp()
    {
        await using var stream = TestArchiveHelper.CreateValidArchiveStream();
        var extractor = new AutomationPackageExtractor();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir, cancellationToken: cts.Token);
        });

        Assert.False(File.Exists(Path.Combine(_destDir, "index.json")));
    }

    [Fact]
    public async Task ExtractAsync_FailureDuringCopy_CleansUpCreatedFilesAndDirectories()
    {
        // Pre-create sub/conflict as a directory so that creating a file named sub/conflict throws InvalidOperationException
        string conflictDirPath = Path.Combine(_destDir, "sub", "conflict.txt");
        Directory.CreateDirectory(conflictDirPath);

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("sub/conflict.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("cannot overwrite directory with file");
        });

        var extractor = new AutomationPackageExtractor();

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        // Verify partial file (index.json) was rolled back and deleted
        Assert.False(File.Exists(Path.Combine(_destDir, "index.json")));
    }

    #region Blocker A Regression Tests: Ancestor Symlink/Reparse-Point Protections

    [Fact]
    public async Task ExtractAsync_PreexistingNestedJunctionOrSymlink_OutsideRoot_RejectsExtractionWithoutWritingOutside()
    {
        string outsideDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Outside_" + Guid.NewGuid());
        Directory.CreateDirectory(outsideDir);
        _extraCleanupDirs.Add(outsideDir);

        string nestedLink = Path.Combine(_destDir, "nested_link");
        bool linkCreated = TryCreateJunctionOrSymlink(nestedLink, outsideDir);

        if (!linkCreated)
        {
            // If the host OS environment cannot create junctions or symlinks, fail explicitly rather than fake-pass
            Assert.Fail("The current platform/user environment does not permit creating directory junctions or symlinks. Cannot verify reparse point safety boundary.");
            return;
        }

        // Archive with entry targeting below the reparse point
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("nested_link/sub/escaped.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("evil payload outside root");
        });

        var extractor = new AutomationPackageExtractor();

        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.Contains("symbolic link or reparse point", ex.Message, StringComparison.OrdinalIgnoreCase);

        // Security assertion: no file was created outside the extraction root
        Assert.False(File.Exists(Path.Combine(outsideDir, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(outsideDir, "sub", "escaped.txt")));
    }

    [Fact]
    public async Task ExtractAsync_PreexistingNestedReparsePoint_DirectLeaf_RejectsExtraction()
    {
        string outsideDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_OutsideLeaf_" + Guid.NewGuid());
        Directory.CreateDirectory(outsideDir);
        _extraCleanupDirs.Add(outsideDir);

        string nestedLink = Path.Combine(_destDir, "link_folder");
        bool linkCreated = TryCreateJunctionOrSymlink(nestedLink, outsideDir);

        if (!linkCreated)
        {
            Assert.Fail("Directory junction/symlink creation unsupported in current environment.");
            return;
        }

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("link_folder/payload.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("payload");
        });

        var extractor = new AutomationPackageExtractor();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.False(File.Exists(Path.Combine(outsideDir, "payload.txt")));
    }

    [Fact]
    public async Task ExtractAsync_ExplicitDirectoryEntry_ThroughReparsePoint_RejectsExtraction()
    {
        string outsideDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_OutsideExplicit_" + Guid.NewGuid());
        Directory.CreateDirectory(outsideDir);
        _extraCleanupDirs.Add(outsideDir);

        string nestedLink = Path.Combine(_destDir, "link_dir");
        bool linkCreated = TryCreateJunctionOrSymlink(nestedLink, outsideDir);

        if (!linkCreated)
        {
            Assert.Fail("Directory junction/symlink creation unsupported in current environment.");
            return;
        }

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            archive.CreateEntry("link_dir/explicit_sub/");
        });

        var extractor = new AutomationPackageExtractor();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir);
        });

        Assert.False(Directory.Exists(Path.Combine(outsideDir, "explicit_sub")));
    }

    [Fact]
    public async Task ExtractAsync_ValidDeepNestedDirectories_ExtractsSuccessfully()
    {
        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("deep/level1/level2/level3/file.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("deeply nested content");
        });

        var extractor = new AutomationPackageExtractor();
        await extractor.ExtractAsync(stream, _destDir);

        string deepFile = Path.Combine(_destDir, "deep", "level1", "level2", "level3", "file.txt");
        Assert.True(File.Exists(deepFile));
        string content = await File.ReadAllTextAsync(deepFile);
        Assert.Equal("deeply nested content", content);
    }

    #endregion

    #region Blocker B Regression Tests: Overwrite Rollback and Data Preservation

    [Fact]
    public async Task ExtractAsync_OverwriteExistingTrue_SuccessfulOverwrite_UpdatesFileContents()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        await File.WriteAllTextAsync(indexPath, "{\"original\": true}");

        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        var extractor = new AutomationPackageExtractor();
        await extractor.ExtractAsync(stream, _destDir, new PackageExtractionOptions { OverwriteExisting = true });

        string updated = await File.ReadAllTextAsync(indexPath);
        Assert.Contains("\"formatVersion\": \"0.1\"", updated);
    }

    [Fact]
    public async Task ExtractAsync_FailureAfterOverwrite_RestoresPreexistingFileAndCleansUpCreatedFiles()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        const string originalContent = "{\"preexisting\": \"DO_NOT_DESTROY_ME\"}";
        await File.WriteAllTextAsync(indexPath, originalContent);

        string unrelatedPath = Path.Combine(_destDir, "unrelated.txt");
        const string unrelatedContent = "unrelated preexisting file";
        await File.WriteAllTextAsync(unrelatedPath, unrelatedContent);

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1", "overwritten": true }""");

            var e2 = archive.CreateEntry("new_entry.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("new entry data");
        });

        var extractor = new AutomationPackageExtractor();

        // Inject deterministic failure immediately after index.json is written
        extractor.OnAfterExtractEntryAsync = entryName =>
        {
            if (entryName == "index.json")
            {
                throw new IOException("Deterministic failure injected after index.json overwrite.");
            }
            return Task.CompletedTask;
        };

        var ex = await Assert.ThrowsAsync<IOException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir, new PackageExtractionOptions { OverwriteExisting = true });
        });

        Assert.Contains("Deterministic failure injected", ex.Message);

        // Crucial transactional assertions:
        // 1. Preexisting file index.json MUST be restored to original content
        string restoredIndex = await File.ReadAllTextAsync(indexPath);
        Assert.Equal(originalContent, restoredIndex);

        // 2. Unrelated preexisting file MUST be untouched
        string restoredUnrelated = await File.ReadAllTextAsync(unrelatedPath);
        Assert.Equal(unrelatedContent, restoredUnrelated);

        // 3. New entry must NOT be left on disk
        Assert.False(File.Exists(Path.Combine(_destDir, "new_entry.txt")));
    }

    [Fact]
    public async Task ExtractAsync_FailureBeforeLaterFileCopy_RestoresOverwrittenFileAndCleansUp()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        const string originalIndex = "{\"preexisting\": \"KEEP_ME\"}";
        await File.WriteAllTextAsync(indexPath, originalIndex);

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("nested/file.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("nested content");
        });

        var extractor = new AutomationPackageExtractor();

        // Inject failure right before nested/file.txt is extracted
        extractor.OnBeforeExtractEntryAsync = entryName =>
        {
            if (entryName == "nested/file.txt")
            {
                throw new InvalidOperationException("Injected write failure before nested/file.txt.");
            }
            return Task.CompletedTask;
        };

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir, new PackageExtractionOptions { OverwriteExisting = true });
        });

        // 1. Overwritten index.json is restored
        string content = await File.ReadAllTextAsync(indexPath);
        Assert.Equal(originalIndex, content);

        // 2. nested/file.txt does not exist
        Assert.False(File.Exists(Path.Combine(_destDir, "nested", "file.txt")));

        // 3. Created intermediate directory 'nested' is rolled back and removed
        Assert.False(Directory.Exists(Path.Combine(_destDir, "nested")));
    }

    [Fact]
    public async Task ExtractAsync_CancellationAfterOverwrite_PropagatesCancellationAndRestoresOverwrittenFile()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        const string originalIndex = "{\"preexisting\": \"CANCELLATION_TEST\"}";
        await File.WriteAllTextAsync(indexPath, originalIndex);

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("second_file.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("second file content");
        });

        using var cts = new CancellationTokenSource();
        var extractor = new AutomationPackageExtractor();

        extractor.OnAfterExtractEntryAsync = entryName =>
        {
            if (entryName == "index.json")
            {
                // Trigger cancellation right after first entry has overwritten file on disk
                cts.Cancel();
            }
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await extractor.ExtractAsync(
                stream,
                _destDir,
                new PackageExtractionOptions { OverwriteExisting = true },
                cancellationToken: cts.Token);
        });

        // Preexisting index.json MUST be restored
        string content = await File.ReadAllTextAsync(indexPath);
        Assert.Equal(originalIndex, content);

        // Second file was not created
        Assert.False(File.Exists(Path.Combine(_destDir, "second_file.txt")));
    }

    [Fact]
    public async Task ExtractAsync_OverwriteExistingFalse_RefusesToOverwriteAndPreservesPreexistingFile()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        const string originalContent = "{\"preexisting\": true}";
        await File.WriteAllTextAsync(indexPath, originalContent);

        string extraPath = Path.Combine(_destDir, "extra.txt");
        await File.WriteAllTextAsync(extraPath, "extra content");

        await using var stream = TestArchiveHelper.CreateValidArchiveStream();

        var extractor = new AutomationPackageExtractor();
        var options = new PackageExtractionOptions { OverwriteExisting = false };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await extractor.ExtractAsync(stream, _destDir, options);
        });

        Assert.Contains("already exists and OverwriteExisting is false", ex.Message);

        // Preexisting file contents remain intact
        Assert.Equal(originalContent, await File.ReadAllTextAsync(indexPath));
        Assert.Equal("extra content", await File.ReadAllTextAsync(extraPath));
    }

    [Fact]
    public async Task ExtractAsync_RollbackRestorationFailure_ThrowsAggregateException()
    {
        string indexPath = Path.Combine(_destDir, "index.json");
        const string originalContent = "{\"preexisting\": true}";
        await File.WriteAllTextAsync(indexPath, originalContent);

        await using var stream = TestArchiveHelper.CreateRawArchiveStream(archive =>
        {
            var e1 = archive.CreateEntry("index.json");
            using (var w1 = new StreamWriter(e1.Open())) w1.Write("""{ "formatVersion": "0.1" }""");

            var e2 = archive.CreateEntry("fail_entry.txt");
            using (var w2 = new StreamWriter(e2.Open())) w2.Write("fail");
        });

        var extractor = new AutomationPackageExtractor();

        FileStream? lockStream = null;
        try
        {
            extractor.OnAfterExtractEntryAsync = entryName =>
            {
                if (entryName == "index.json")
                {
                    // Lock the file exclusively so rollback File.Copy will fail
                    lockStream = new FileStream(indexPath, FileMode.Open, FileAccess.Read, FileShare.None);
                }
                else if (entryName == "fail_entry.txt")
                {
                    throw new IOException("Trigger failure to initiate rollback.");
                }
                return Task.CompletedTask;
            };

            var ex = await Assert.ThrowsAsync<AggregateException>(async () =>
            {
                await extractor.ExtractAsync(stream, _destDir, new PackageExtractionOptions { OverwriteExisting = true });
            });

            Assert.Contains("Extraction failed and rollback could not restore all files.", ex.Message);
            Assert.Contains(ex.InnerExceptions, inner => inner.Message.Contains("Trigger failure"));
        }
        finally
        {
            lockStream?.Dispose();
        }
    }

    #endregion

    private static bool TryCreateJunctionOrSymlink(string linkPath, string targetPath)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c mklink /J \"{linkPath}\" \"{targetPath}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(startInfo);
                proc?.WaitForExit(5000);
                if (Directory.Exists(linkPath))
                {
                    return true;
                }
            }
            catch
            {
                // Fall through
            }
        }

        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return Directory.Exists(linkPath);
        }
        catch
        {
            return false;
        }
    }
}
