using System.IO.Compression;
using System.Text;
using AutoCore;
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;
using AutoPackages.Abstractions.Metadata;
using NSubstitute;

[assembly: AutoSharpCapability("asm-level-cap", DisplayName = "Assembly Cap", Description = "Assembly Level Cap", IsRequired = false)]

namespace AutoPackages.Tests;

public enum LocalInspectorEnum
{
    None = 0,
    Alpha = 1
}

public sealed class LocalCustomPayload
{
}

[AttributeUsage(AttributeTargets.All)]
public sealed class LocalInspectorTestAttribute : Attribute
{
    public LocalInspectorTestAttribute(string value) => Value = value;
    public string Value { get; }
}

[AutoSharpService(
    ServiceId = "comprehensive-inspector-service",
    DisplayName = "Comprehensive Inspector Service",
    Description = "Covers named attribute arguments and diverse CLR signatures",
    Version = "2.1.0",
    ContractVersion = "1.0",
    Capabilities = new[] { "cap-array-1", "cap-array-2", "asm-level-cap", "" })]
[AutoSharpCapability("cap-attr-1", DisplayName = "Cap Attr 1", Description = "Cap Desc", IsRequired = true)]
[LocalInspectorTest("class-level")]
public sealed class ComprehensiveInspectorTestService : IAutoSharpService
{
    public sealed class NestedIgnoredHelper
    {
    }

    [AutoSharpProperty(Id = "named-prop", DisplayName = "Named Prop", Description = "Prop Desc", IsRequired = true, DefaultValue = 42)]
    [LocalInspectorTest("prop-level")]
    public int ReadOnlyNamedProperty => 42;

    [AutoSharpProperty(DefaultValue = typeof(string))]
    public string TypeDefaultProperty { get; set; } = "default";

    [AutoSharpProperty(DefaultValue = LocalInspectorEnum.Alpha)]
    public int EnumDefaultProperty { get; set; }

    [AutoSharpProperty(DefaultValue = DayOfWeek.Friday)]
    public int ExternalEnumDefaultProperty { get; set; }

    [AutoSharpProperty(DefaultValue = new int[] { 1, 2, 3 })]
    public int[] ArrayDefaultProperty { get; set; } = Array.Empty<int>();

    [AutoSharpProperty("pos-prop", IsRequired = false)]
    public string PositionalProperty { get; set; } = "";

    [AutoSharpProperty]
    public string DefaultIdProperty { get; set; } = "";

    public double UnannotatedProperty { get; set; }

    [AutoSharpAction("pos-action")]
    [AutoSharpOutput("pos-output")]
    public string ExecutePositional(
        [AutoSharpParameter("pos-param", IsRequired = true)]
        string input,
        int unannotatedParam) => input;

    [AutoSharpAction(Id = "named-action", DisplayName = "Named Action", Description = "Action Desc", RequiredCapabilities = new[] { "cap-attr-1" })]
    [AutoSharpOutput(Id = "named-output", DisplayName = "Named Output", Description = "Output Desc")]
    [LocalInspectorTest("method-level")]
    public string ExecuteNamed(
        [AutoSharpParameter(Name = "named-param", DisplayName = "Named Param", Description = "Param Desc", IsRequired = false, DefaultValue = "abc")]
        [LocalInspectorTest("param-level")]
        string input,
        IServiceExecutionContext context,
        CancellationToken cancellationToken) => input;

    [AutoSharpAction]
    [return: AutoSharpOutput(Id = "return-param-output", DisplayName = "Return Output", Description = "Return Desc")]
    public Task<byte[]> ExecuteVariousTypesAsync(
        sbyte sb,
        byte by,
        short s,
        ushort us,
        uint ui,
        long l,
        ulong ul,
        float f,
        double d,
        decimal dec,
        bool b,
        char ch,
        nint nativeInt,
        DateTime dt,
        DateTimeOffset dto,
        Guid guid,
        object obj,
        LocalCustomPayload localPayload,
        byte[] bytes,
        int[] intArray,
        int[,] matrix,
        in int inValue,
        ref int refValue,
        List<string> genericList) => Task.FromResult(bytes);

    [AutoSharpAction]
    public Task<int> ExecuteDefaultOutputTaskAsync(int count) => Task.FromResult(count);

    [AutoSharpAction]
    public void ExecuteVoidAction([AutoSharpParameter] int x = 5)
    {
    }

    [AutoSharpAction]
    public Task ExecuteTaskAction() => Task.CompletedTask;

    [AutoSharpAction]
    public T ExecuteGenericMethod<T>(T value) => value;

    public static void StaticIgnoredMethod()
    {
    }

    private void PrivateIgnoredMethod()
    {
    }

    public void UnmarkedPublicMethod()
    {
    }
}

[AutoSharpService("generic-inspector-test-service", DisplayName = "Generic Inspector Test Service")]
public class GenericInspectorTestService<TItem> : IAutoSharpService
{
    [AutoSharpAction]
    public TItem EchoClassTypeParam(TItem item) => item;
}

public class ValidFallbackService : IAutoSharpService
{
    [AutoSharpAction]
    public string EchoDefaultOutput(string msg) => msg;
}

public class ServicePackageComprehensiveCoverageTests
{
    [Fact]
    public void ServiceAssemblyInspectionResult_And_ServicePackageValidationResult_CoverAllFactoryAndHelperMethods()
    {
        var emptyInspection = ServiceAssemblyInspectionResult.Empty(null, false);
        Assert.Equal("Unknown", emptyInspection.AssemblyName);
        Assert.False(emptyInspection.HasValidMetadata);
        Assert.Null(emptyInspection.AssemblyLevelServiceAttribute);
        Assert.Null(emptyInspection.ErrorMessage);

        var namedEmpty = ServiceAssemblyInspectionResult.Empty("Custom.dll", true);
        Assert.Equal("Custom.dll", namedEmpty.AssemblyName);
        Assert.True(namedEmpty.HasValidMetadata);

        var metadata = new ServicePackageMetadata(
            "Pkg.Id",
            "1.0.0",
            "Title",
            "Desc",
            "Authors",
            "MIT",
            new[] { "service" },
            new[] { "net10.0" },
            Array.Empty<ServicePackageDependencyGroup>(),
            Array.Empty<ServicePackageDependency>(),
            new[] { "lib/net10.0/Pkg.Id.dll" });

        var svc = new ServiceDescriptor("svc-id", "Svc Name");

        var validRes = ServicePackageValidationResult.ValidPackage(metadata, new[] { svc });
        Assert.True(validRes.IsValid);
        Assert.Single(validRes.Services);

        var notSvc = ServicePackageValidationResult.NotAService("Not a service", metadata, "pkg.nupkg");
        Assert.False(notSvc.IsValid);
        Assert.Single(notSvc.Infos);

        var invalidPkg = ServicePackageValidationResult.InvalidPackage("ERR01", "Invalid", "pkg.nupkg", metadata);
        Assert.False(invalidPkg.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, invalidPkg.Classification);

        var incompatPkg = ServicePackageValidationResult.IncompatiblePackage("ERR02", "Incompatible", "pkg.nupkg", metadata);
        Assert.False(incompatPkg.IsValid);
        Assert.Equal(ServicePackageClassification.Incompatible, incompatPkg.Classification);

        var corruptPkg = ServicePackageValidationResult.Corrupt("ERR03", "Corrupt", "pkg.nupkg");
        Assert.False(corruptPkg.IsValid);
        Assert.Equal(ServicePackageClassification.Corrupted, corruptPkg.Classification);

        var custom = new ServicePackageValidationResult();
        custom.AddInfo("INF1", "info", "p");
        custom.AddWarning("WRN1", "warn", "p");
        custom.AddService(svc);
        Assert.True(custom.IsValid);
        Assert.Single(custom.Infos);
        Assert.Single(custom.Warnings);

        custom.AddError("ERR1", "err", "p");
        Assert.False(custom.IsValid);
        Assert.Single(custom.Errors);

        Assert.Throws<ArgumentNullException>(() => custom.AddDiagnostic(null!));
        Assert.Throws<ArgumentNullException>(() => custom.AddService(null!));
    }

    [Fact]
    public void ServicePackageReader_CoversFileReadLimitsSubfolderNuspecAndAllParseNuspecBranches()
    {
        var reader = new ServicePackageReader();

        Assert.Throws<ArgumentException>(() => reader.Read(""));
        Assert.Throws<ArgumentNullException>(() => reader.Read((Stream)null!));

        // Write a valid package to a temp file and read by path
        var tempFile = Path.Combine(Path.GetTempPath(), $"AutoPackagesReaderTest_{Guid.NewGuid():N}.nupkg");
        try
        {
            var nuspec = ServicePackageTestHelper.CreateValidNuspec("Temp.Pkg", "1.0.0", targetFramework: null, tags: "plugin", extraDependencies: new[]
            {
                "<dependency id=\"Newtonsoft.Json\" version=\"13.0.3\" />"
            });
            var files = new Dictionary<string, byte[]>
            {
                ["lib/net10.0/Temp.Pkg.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
                ["lib/net10.0/Second.dll"] = ServicePackageTestHelper.GetOrdinaryAssemblyBytes(),
                ["lib/net10.0/readme.txt"] = "doc"u8.ToArray(),
                ["lib//empty-tfm.txt"] = "x"u8.ToArray()
            };
            using (var pkgStream = ServicePackageTestHelper.CreatePackageStream("Temp.Pkg", nuspec, files))
            using (var fs = File.Create(tempFile))
            {
                pkgStream.CopyTo(fs);
            }

            var info = reader.Read(tempFile);
            Assert.Equal("Temp.Pkg", info.Metadata.PackageId);
            Assert.True(info.IsMarkedAsService);
            Assert.Single(info.Metadata.TargetFrameworks!);
            Assert.Equal(2, info.Metadata.AssemblyFiles!.Count);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }

        // Subfolder .nuspec and "autosharp" tag and ordinary assembly
        using (var subNuspecStream = new MemoryStream())
        {
            using (var zip = new ZipArchive(subNuspecStream, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entry = zip.CreateEntry("nested/sub.nuspec");
                using var w = new StreamWriter(entry.Open());
                w.Write("""
                <package>
                  <metadata>
                    <id>SubPkg</id>
                    <version>1.0.0</version>
                    <title>Sub Title</title>
                    <license>MIT</license>
                    <tags>autosharp</tags>
                    <dependencies />
                  </metadata>
                </package>
                """);
            }
            subNuspecStream.Position = 0;
            var subInfo = reader.Read(subNuspecStream);
            Assert.Equal("SubPkg", subInfo.Metadata.PackageId);
            Assert.Equal("Sub Title", subInfo.Metadata.Title);
            Assert.Equal("MIT", subInfo.Metadata.License);
            Assert.True(subInfo.IsMarkedAsService);
        }

        // ParseNuspec with minimal empty metadata (no id, version, tags, dependencies)
        using (var minimalXml = new MemoryStream("<package><metadata></metadata></package>"u8.ToArray()))
        {
            var minMeta = ServicePackageReader.ParseNuspec(minimalXml);
            Assert.Equal(string.Empty, minMeta.PackageId);
            Assert.Empty(minMeta.Tags!);
            Assert.Empty(minMeta.AllDependencies!);
        }

        // ParseNuspec with duplicate targetFramework in dependency groups and missing attributes
        using (var dupGroupXml = new MemoryStream("""
        <package>
          <metadata>
            <id>DupGroup</id>
            <version>1.0.0</version>
            <dependencies>
              <group targetFramework="net10.0">
                <dependency />
              </group>
              <group targetFramework="net10.0" />
              <group />
            </dependencies>
          </metadata>
        </package>
        """u8.ToArray()))
        {
            var dupMeta = ServicePackageReader.ParseNuspec(dupGroupXml, packageEntries: null);
            Assert.Single(dupMeta.TargetFrameworks!);
        }

        // MaxEntryCount, MaxSingleFileSize, MaxTotalUncompressedSize exceeded
        using (var s1 = ServicePackageTestHelper.CreatePackageStream("P", ServicePackageTestHelper.CreateValidNuspec()))
        {
            Assert.Throws<InvalidOperationException>(() =>
                reader.Read(s1, new ServicePackageValidationOptions { MaxEntryCount = 0 }));
        }

        using (var s2 = ServicePackageTestHelper.CreatePackageStream("P", ServicePackageTestHelper.CreateValidNuspec()))
        {
            Assert.Throws<InvalidOperationException>(() =>
                reader.Read(s2, new ServicePackageValidationOptions { MaxSingleFileSize = 5 }));
        }

        using (var s3 = ServicePackageTestHelper.CreatePackageStream("P", ServicePackageTestHelper.CreateValidNuspec()))
        {
            Assert.Throws<InvalidOperationException>(() =>
                reader.Read(s3, new ServicePackageValidationOptions { MaxTotalUncompressedSize = 5 }));
        }

        // ParseNuspec missing <metadata>
        using (var badXml = new MemoryStream("<package></package>"u8.ToArray()))
        {
            Assert.Throws<InvalidDataException>(() => ServicePackageReader.ParseNuspec(badXml));
        }
    }

    [Fact]
    public void ServicePackageValidator_CoversFilePathsLimitsTargetFrameworksAndVersionRanges()
    {
        var validator = new ServicePackageValidator();

        // Empty/whitespace path
        var emptyPathRes = validator.Validate("   ");
        Assert.Equal(ServicePackageClassification.Corrupted, emptyPathRes.Classification);

        // Valid and locked file path validation
        var tempPkgFile = Path.Combine(Path.GetTempPath(), $"AutoPkgVal_{Guid.NewGuid():N}.nupkg");
        try
        {
            var validFiles = new Dictionary<string, byte[]>
            {
                ["lib/net10.0/SampleTextService.dll"] = ServicePackageTestHelper.GetValidSampleAssemblyBytes()
            };
            using (var validPkgStream = ServicePackageTestHelper.CreatePackageStream("sample-text-service", ServicePackageTestHelper.CreateValidNuspec("sample-text-service", "1.0.0"), validFiles))
            using (var fs = File.Create(tempPkgFile))
            {
                validPkgStream.CopyTo(fs);
            }

            var fileRes = validator.Validate(tempPkgFile, new ServicePackageValidationOptions { RequireMatchingServiceId = true });
            Assert.True(fileRes.IsValid);

            using (var lockStream = new FileStream(tempPkgFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var lockedRes = validator.Validate(tempPkgFile);
                Assert.Equal(ServicePackageClassification.Corrupted, lockedRes.Classification);
                Assert.Contains(lockedRes.Errors, e => e.Code == ServicePackageDiagnosticCodes.CorruptPackageArchive);
            }
        }
        finally
        {
            if (File.Exists(tempPkgFile)) File.Delete(tempPkgFile);
        }

        // Inspector with assemblyName = null on valid and corrupt streams
        var inspector = new ServicePackageAssemblyInspector();
        using (var validAsmStream = new MemoryStream(ServicePackageTestHelper.GetCurrentAssemblyBytes()))
        {
            var unnamedInspection = inspector.Inspect(validAsmStream, assemblyName: null);
            Assert.True(unnamedInspection.HasValidMetadata);
            Assert.False(string.IsNullOrWhiteSpace(unnamedInspection.AssemblyName));
        }
        using (var corruptStream = new MemoryStream(new byte[] { 1, 2, 3 }))
        {
            var unnamedCorrupt = inspector.Inspect(corruptStream, assemblyName: null);
            Assert.False(unnamedCorrupt.HasValidMetadata);
            Assert.Equal("Unknown", unnamedCorrupt.AssemblyName);
        }

        // Null stream & non-readable stream
        var nullStreamRes = validator.Validate((Stream)null!);
        Assert.Equal(ServicePackageClassification.Corrupted, nullStreamRes.Classification);

        var closedStream = new MemoryStream(new byte[] { 1, 2, 3 });
        closedStream.Close();
        var closedRes = validator.Validate(closedStream);
        Assert.Equal(ServicePackageClassification.Corrupted, closedRes.Classification);

        // MaxSingleFileSize & MaxTotalUncompressedSize limits
        using (var sSingle = ServicePackageTestHelper.CreatePackageStream("Lim", ServicePackageTestHelper.CreateValidNuspec()))
        {
            var rSingle = validator.Validate(sSingle, new ServicePackageValidationOptions { MaxSingleFileSize = 5 });
            Assert.Equal(ServicePackageClassification.Invalid, rSingle.Classification);
            Assert.Contains(rSingle.Errors, e => e.Code == ServicePackageDiagnosticCodes.ResourceSafetyViolation);
        }

        using (var sTotal = ServicePackageTestHelper.CreatePackageStream("Lim", ServicePackageTestHelper.CreateValidNuspec()))
        {
            var rTotal = validator.Validate(sTotal, new ServicePackageValidationOptions { MaxTotalUncompressedSize = 5 });
            Assert.Equal(ServicePackageClassification.Invalid, rTotal.Classification);
            Assert.Contains(rTotal.Errors, e => e.Code == ServicePackageDiagnosticCodes.ResourceSafetyViolation);
        }

        // TargetFramework = net9.0 compatibility (net8.0, net9.0, netstandard2.1, netstandard2.0 are compatible; net10.0 is not)
        var net8Nuspec = ServicePackageTestHelper.CreateValidNuspec("Net8Pkg", "1.0.0", targetFramework: "net8.0");
        var net8Files = new Dictionary<string, byte[]>
        {
            ["lib/net8.0/Net8Pkg.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
            ["lib/net9.0/Net9Pkg.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
            ["lib/netstandard2.1/NetStd21.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
            ["lib/netstandard2.0/NetStd20.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes(),
            ["content/not-lib.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };
        using (var net8Stream = ServicePackageTestHelper.CreatePackageStream("Net8Pkg", net8Nuspec, net8Files))
        {
            var net9Result = validator.Validate(net8Stream, new ServicePackageValidationOptions
            {
                TargetFramework = "net9.0",
                StrictDependencyValidation = false
            });
            Assert.True(net9Result.IsValid);
        }

        // Incompatible with net9.0 when package only has net10.0 and no dependency groups in nuspec ("none declared")
        var noGroupNuspec = """
        <?xml version="1.0" encoding="utf-8"?>
        <package>
          <metadata>
            <id>Net10Only</id>
            <version>1.0.0</version>
            <authors>Test</authors>
            <description>Desc</description>
          </metadata>
        </package>
        """;
        var net10OnlyFiles = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/Net10Only.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };
        using (var net10OnlyStream = ServicePackageTestHelper.CreatePackageStream("Net10Only", noGroupNuspec, net10OnlyFiles))
        {
            var net9Incompat = validator.Validate(net10OnlyStream, new ServicePackageValidationOptions { TargetFramework = "net9.0" });
            Assert.Equal(ServicePackageClassification.Incompatible, net9Incompat.Classification);
        }

        // Unknown target framework consumer (e.g. net6.0 when package has net8.0)
        using (var net8Stream2 = ServicePackageTestHelper.CreatePackageStream("Net8Pkg", net8Nuspec, net8Files))
        {
            var net6Result = validator.Validate(net8Stream2, new ServicePackageValidationOptions { TargetFramework = "net6.0" });
            Assert.Equal(ServicePackageClassification.Incompatible, net6Result.Classification);
        }

        // Package ID > 128 chars
        var longId = new string('a', 130);
        using (var longIdStream = ServicePackageTestHelper.CreatePackageStream("LongId", ServicePackageTestHelper.CreateValidNuspec(longId, "1.0.0")))
        {
            var longIdRes = validator.Validate(longIdStream);
            Assert.Contains(longIdRes.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidPackageIdentity);
        }

        // Diverse valid and invalid dependency version ranges
        var depsNuspec = ServicePackageTestHelper.CreateValidNuspec(
            "RangeTestPkg",
            "1.0.0",
            extraDependencies: new[]
            {
                "<dependency id=\"Valid.Floating\" version=\"1.0.*\" />",
                "<dependency id=\"Valid.Operator\" version=\"&gt;= 1.2.0\" />",
                "<dependency id=\"Valid.ExactBracket\" version=\"[1.5.0]\" />",
                "<dependency id=\"Valid.TwoPartRange\" version=\"[1.0, 2.0)\" />",
                "<dependency id=\"Valid.SinglePartRange\" version=\"[1, 2]\" />",
                "<dependency id=\"Valid.PreReleaseRange\" version=\"[1.0.0-alpha, 2.0.0+build]\" />",
                "<dependency id=\"Valid.LowerOnly\" version=\"[1.0.0, )\" />",
                "<dependency id=\"Valid.UpperOnly\" version=\"(, 2.0.0]\" />",
                "<dependency id=\"Valid.EmptyVersion\" />",
                "<dependency id=\"Invalid.MinGreaterMax\" version=\"[2.0.0, 1.0.0]\" />",
                "<dependency id=\"Invalid.EqualExclusiveStart\" version=\"(1.0.0, 1.0.0]\" />",
                "<dependency id=\"Invalid.EmptyBracket\" version=\"[]\" />",
                "<dependency id=\"Invalid.ParenSingle\" version=\"(1.0.0)\" />",
                "<dependency id=\"Invalid.EmptySides\" version=\"[,]\" />",
                "<dependency id=\"Invalid.BadMin\" version=\"[bad, 2.0.0]\" />",
                "<dependency id=\"Invalid.BadMax\" version=\"[1.0.0, bad]\" />",
                "<dependency id=\"Invalid.EqualExclusive\" version=\"[1.0.0, 1.0.0)\" />",
                "<dependency id=\"Invalid.Unparseable\" version=\"not_a_version\" />",
                "<dependency id=\"\" version=\"1.0.0\" />"
            });
        using (var depsStream = ServicePackageTestHelper.CreatePackageStream("RangeTestPkg", depsNuspec, net8Files))
        {
            var depsRes = validator.Validate(depsStream);
            Assert.False(depsRes.IsValid);
            Assert.Contains(depsRes.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidDependency);
            Assert.Contains(depsRes.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidDependencyVersion);
        }

        // Corrupt assembly inside lib/net10.0/
        var corruptAsmFiles = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/Corrupt.dll"] = new byte[] { 9, 8, 7, 6 }
        };
        using (var corruptAsmStream = ServicePackageTestHelper.CreatePackageStream("CorruptAsmPkg", ServicePackageTestHelper.CreateValidNuspec("CorruptAsmPkg", "1.0.0"), corruptAsmFiles))
        {
            var corruptAsmRes = validator.Validate(corruptAsmStream);
            Assert.False(corruptAsmRes.IsValid);
            Assert.Contains(corruptAsmRes.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidAssemblyMetadata);
        }

        // Contract validation diagnostics with Warning and Info severities mapped in ServicePackageValidator
        var mockInspector = Substitute.For<ServicePackageAssemblyInspector>();
        var badDescriptor = new ServiceDescriptor("bad-svc");
        var contractValidation = new ServiceContractValidationResult();
        contractValidation.AddError("SVC001", "Error diag", "tgt1");
        contractValidation.AddWarning("SVC002", "Warn diag", "tgt2");
        contractValidation.AddInfo("SVC003", "Info diag", "tgt3");

        mockInspector.Inspect(Arg.Any<Stream>(), Arg.Any<string>())
            .Returns(new ServiceAssemblyInspectionResult(
                "MockAssembly",
                HasValidMetadata: true,
                ReferencesAutoPackagesAbstractions: true,
                FoundAnyServiceMarker: true,
                FoundServiceImplementation: true,
                Services: new[] { badDescriptor },
                ContractValidationResults: new[] { contractValidation }));

        var mockValidator = new ServicePackageValidator(mockInspector);
        using (var mockStream = ServicePackageTestHelper.CreatePackageStream("MockPkg", ServicePackageTestHelper.CreateValidNuspec("MockPkg", "1.0.0"), net8Files))
        {
            var mockRes = mockValidator.Validate(mockStream, new ServicePackageValidationOptions { TargetFramework = "net8.0" });
            Assert.False(mockRes.IsValid);
            Assert.NotEmpty(mockRes.Warnings);
            Assert.NotEmpty(mockRes.Infos);
        }
    }
}
