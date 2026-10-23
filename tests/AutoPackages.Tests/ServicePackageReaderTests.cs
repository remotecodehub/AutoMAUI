namespace AutoPackages.Tests;

public class ServicePackageReaderTests
{
    private readonly ServicePackageReader _reader = new();

    [Fact]
    public void Read_ValidPackageStream_ExtractsMetadataAndEntries()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("MyCompany.ReaderTest", "1.2.3", tags: "service autosharp test");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/MyCompany.ReaderTest.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
            ["README.md"] = "Hello"u8.ToArray()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("MyCompany.ReaderTest", nuspec, files);
        var info = _reader.Read(stream);

        Assert.NotNull(info);
        Assert.True(info.IsMarkedAsService);
        Assert.Equal("MyCompany.ReaderTest", info.Metadata.PackageId);
        Assert.Equal("1.2.3", info.Metadata.PackageVersion);
        Assert.Contains(info.PackageEntries, e => e.EndsWith(".nuspec"));
        Assert.Contains(info.PackageEntries, e => e == "lib/net10.0/MyCompany.ReaderTest.dll");
        Assert.Contains(info.PackageEntries, e => e == "README.md");
        Assert.NotEmpty(info.DiscoveredServices!);
    }

    [Fact]
    public void Read_NonExistentFile_ThrowsFileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() =>
            _reader.Read("C:\\NonExistent_Path\\Fake.1.0.0.nupkg"));
    }

    [Fact]
    public void Read_MissingNuspec_ThrowsInvalidDataException()
    {
        var memStream = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(memStream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            var entry = archive.CreateEntry("dummy.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("hello");
        }
        memStream.Position = 0;

        Assert.Throws<InvalidDataException>(() => _reader.Read(memStream));
    }
}

