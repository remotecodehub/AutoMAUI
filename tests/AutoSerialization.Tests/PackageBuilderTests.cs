using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AutoCore;
using NSubstitute;

namespace AutoSerialization.Tests;

public class PackageBuilderTests : IDisposable
{
    private readonly string _testWorkspaceDir;
    private readonly List<string> _tempFiles = new();

    public PackageBuilderTests()
    {
        _testWorkspaceDir = Path.Combine(Path.GetTempPath(), "AutoMAUI_Test_" + Guid.NewGuid());
        Directory.CreateDirectory(_testWorkspaceDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testWorkspaceDir))
            {
                Directory.Delete(_testWorkspaceDir, recursive: true);
            }
            foreach (var file in _tempFiles)
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_RepresentativeWorkspace_BuildsValidArchive()
    {
        // 1. Setup representative workspace
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");

        string autoDir = Path.Combine(_testWorkspaceDir, "automation");
        Directory.CreateDirectory(autoDir);
        File.WriteAllText(Path.Combine(autoDir, "graph.json"), """{ "nodes": [] }""");

        string scriptsDir = Path.Combine(autoDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "setup.cs"), "// setup script");

        string assetsDir = Path.Combine(_testWorkspaceDir, "assets");
        Directory.CreateDirectory(assetsDir);
        File.WriteAllText(Path.Combine(assetsDir, "data.csv"), "a,b,c");

        File.WriteAllText(Path.Combine(_testWorkspaceDir, "README.md"), "# Workspace");

        // 2. Build
        var builder = new AutomationPackageBuilder();
        await using var outStream = new MemoryStream();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, outStream);

        outStream.Position = 0;
        using var archive = new ZipArchive(outStream, ZipArchiveMode.Read);

        // Verify root index.json exists without enclosing folder
        var indexEntry = archive.GetEntry("index.json");
        Assert.NotNull(indexEntry);

        // Verify other representative files exist at expected relative paths
        Assert.NotNull(archive.GetEntry("automation/graph.json"));
        Assert.NotNull(archive.GetEntry("automation/scripts/setup.cs"));
        Assert.NotNull(archive.GetEntry("assets/data.csv"));
        Assert.NotNull(archive.GetEntry("README.md"));

        // Verify no extra enclosing folder like "AutoMAUI_Test_.../index.json"
        Assert.Null(archive.Entries.FirstOrDefault(e => e.FullName.Contains('\\')));
        Assert.True(archive.Entries.All(e => !e.FullName.StartsWith(_testWorkspaceDir)));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_OptionalDirectories_AreNotFabricated()
    {
        // Workspace with only index.json and README.md (no automation/ or assets/ directories)
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "README.md"), "# Minimal");

        var builder = new AutomationPackageBuilder();
        await using var outStream = new MemoryStream();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, outStream);

        outStream.Position = 0;
        using var archive = new ZipArchive(outStream, ZipArchiveMode.Read);

        Assert.Equal(2, archive.Entries.Count);
        Assert.NotNull(archive.GetEntry("index.json"));
        Assert.NotNull(archive.GetEntry("README.md"));
        Assert.Null(archive.GetEntry("automation/"));
        Assert.Null(archive.GetEntry("assets/"));
        Assert.Null(archive.GetEntry("config/"));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_Deterministic_ProducesByteIdenticalOutput()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "README.md"), "# Determinism");

        string subDir = Path.Combine(_testWorkspaceDir, "sub");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "file.txt"), "deterministic file content");

        var builder = new AutomationPackageBuilder();

        await using var stream1 = new MemoryStream();
        await using var stream2 = new MemoryStream();

        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, stream1);
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, stream2);

        byte[] bytes1 = stream1.ToArray();
        byte[] bytes2 = stream2.ToArray();

        string hash1 = Convert.ToHexString(SHA256.HashData(bytes1));
        string hash2 = Convert.ToHexString(SHA256.HashData(bytes2));

        Assert.Equal(hash1, hash2);
        Assert.Equal(bytes1, bytes2);
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_ExcludesIgnoredPatterns()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");

        // Git folder and bin folder
        string gitDir = Path.Combine(_testWorkspaceDir, ".git");
        Directory.CreateDirectory(gitDir);
        File.WriteAllText(Path.Combine(gitDir, "HEAD"), "ref: refs/heads/main");

        string binDir = Path.Combine(_testWorkspaceDir, "bin");
        Directory.CreateDirectory(binDir);
        File.WriteAllText(Path.Combine(binDir, "app.dll"), "compiled binary");

        var builder = new AutomationPackageBuilder();
        await using var outStream = new MemoryStream();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, outStream);

        outStream.Position = 0;
        using var archive = new ZipArchive(outStream, ZipArchiveMode.Read);

        Assert.NotNull(archive.GetEntry("index.json"));
        Assert.Null(archive.GetEntry(".git/HEAD"));
        Assert.Null(archive.GetEntry("bin/app.dll"));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_ValidationFailure_ThrowsPackageValidationException()
    {
        // Mock the validator using NSubstitute
        var mockValidator = Substitute.For<IAutomationPackageValidator>();
        var failedResult = PackageValidationResult.Failure(
            DiagnosticCodes.MissingIndexJson,
            "Mocked validation error: index.json is missing.");

        mockValidator.ValidateWorkspaceAsync(
            Arg.Any<string>(),
            Arg.Any<PackageValidationOptions?>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(failedResult));

        var builder = new AutomationPackageBuilder(mockValidator);
        await using var outStream = new MemoryStream();

        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(_testWorkspaceDir, outStream);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.MissingIndexJson);
        await mockValidator.Received(1).ValidateWorkspaceAsync(
            _testWorkspaceDir,
            null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");

        var builder = new AutomationPackageBuilder();
        await using var outStream = new MemoryStream();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(_testWorkspaceDir, outStream, cancellationToken: cts.Token);
        });
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_ToFile_CreatesDestinationDirectoryAndFile()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");

        string deepDir = Path.Combine(Path.GetTempPath(), "Deep_" + Guid.NewGuid(), "SubDir");
        string destZip = Path.Combine(deepDir, "package.zip");
        _tempFiles.Add(destZip);

        var builder = new AutomationPackageBuilder();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, destZip);

        Assert.True(File.Exists(destZip));
        using var archive = ZipFile.OpenRead(destZip);
        Assert.NotNull(archive.GetEntry("index.json"));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_NonExistentSource_ThrowsDirectoryNotFoundException()
    {
        string fakeDir = Path.Combine(Path.GetTempPath(), "FakeSource_" + Guid.NewGuid());
        var builder = new AutomationPackageBuilder();

        await using var ms = new MemoryStream();
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(fakeDir, ms);
        });
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_SkipValidation_BuildsEvenIfIndexMissing()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "README.md"), "# No index");
        var builder = new AutomationPackageBuilder();
        var options = new PackageBuildOptions { ValidateBeforeBuilding = false };

        await using var ms = new MemoryStream();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, ms, options);

        ms.Position = 0;
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("README.md"));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_NonDeterministic_BuildsSuccessfully()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.1" }""");
        var builder = new AutomationPackageBuilder();
        var options = new PackageBuildOptions { Deterministic = false };

        await using var ms = new MemoryStream();
        await builder.BuildFromDirectoryAsync(_testWorkspaceDir, ms, options);

        ms.Position = 0;
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("index.json"));
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_FutureFormatVersion_ThrowsPackageValidationException()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "99.0" }""");
        var builder = new AutomationPackageBuilder();

        await using var ms = new MemoryStream();
        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(_testWorkspaceDir, ms);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.UnsupportedFormatVersion);
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_OlderFormatVersion_ThrowsPackageValidationException()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "0.0" }""");
        var builder = new AutomationPackageBuilder();

        await using var ms = new MemoryStream();
        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(_testWorkspaceDir, ms);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.UnsupportedOlderFormatVersion);
    }

    [Fact]
    public async Task BuildFromDirectoryAsync_MalformedFormatVersion_ThrowsPackageValidationException()
    {
        File.WriteAllText(Path.Combine(_testWorkspaceDir, "index.json"), """{ "formatVersion": "abc" }""");
        var builder = new AutomationPackageBuilder();

        await using var ms = new MemoryStream();
        var ex = await Assert.ThrowsAsync<PackageValidationException>(async () =>
        {
            await builder.BuildFromDirectoryAsync(_testWorkspaceDir, ms);
        });

        Assert.Contains(ex.ValidationResult.Errors, e => e.Code == DiagnosticCodes.InvalidFormatVersion);
    }
}
