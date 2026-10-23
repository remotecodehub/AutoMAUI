using System.Diagnostics;
using AutoCore;
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Metadata;
using NSubstitute;

namespace AutoPackages.Tests;

public class ServicePackageValidatorTests
{
    private readonly ServicePackageValidator _validator = new();

    [Fact]
    public void Validate_ValidServicePackage_SucceedsWithValidClassification()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("MyCompany.TestService", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/MyCompany.TestService.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("MyCompany.TestService", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions(), "MyCompany.TestService.1.0.0.nupkg");

        Assert.True(result.IsValid, $"Validation failed: {string.Join("; ", result.Errors)}");
        Assert.Equal(ServicePackageClassification.Valid, result.Classification);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.PackageMetadata);
        Assert.Equal("MyCompany.TestService", result.PackageMetadata.PackageId);
        Assert.Equal("1.0.0", result.PackageMetadata.PackageVersion);

        // Discovered services
        Assert.NotEmpty(result.Services);
        var validSvc = result.Services.FirstOrDefault(s => s.Id == "valid-test-service");
        Assert.NotNull(validSvc);
        Assert.Equal("Valid Test Service", validSvc.DisplayName);
        Assert.Equal(ServiceContractVersion.Current, validSvc.ContractVersion);
        Assert.Contains(validSvc.Capabilities!, c => c.Id == "test-cap");
        Assert.Contains(validSvc.Actions!, a => a.Id == "process");
        Assert.Contains(validSvc.Properties!, p => p.Id == "timeout");
    }

    [Fact]
    public void Validate_OrdinaryNuGetLibrary_ReturnsNotAServicePackage()
    {
        // An ordinary library nuspec without service tags or SDK dependencies
        var nuspec = @"<?xml version=""1.0"" encoding=""utf-8""?>
<package xmlns=""http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"">
  <metadata>
    <id>OrdinaryLibrary</id>
    <version>2.0.0</version>
    <authors>Someone</authors>
    <description>A regular utility library.</description>
    <dependencies>
      <group targetFramework=""net10.0"">
        <dependency id=""System.Text.Json"" version=""9.0.0"" />
      </group>
    </dependencies>
  </metadata>
</package>";

        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/OrdinaryLibrary.dll"] = ServicePackageTestHelper.GetOrdinaryAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("OrdinaryLibrary", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions(), "OrdinaryLibrary.2.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.NotAServicePackage, result.Classification);
        Assert.Empty(result.Errors); // Ordinary libraries produce info, not misleading errors
        var info = result.Infos.FirstOrDefault(i => i.Code == ServicePackageDiagnosticCodes.NotAServicePackage);
        Assert.NotNull(info);
    }

    [Fact]
    public void Validate_MissingServiceMarker_WhenServiceDeclared_FailsWithMissingServiceMarker()
    {
        // Declares service tags and SDK dependency, but assembly has NO [AutoSharpService]
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(
            "FakeService", "1.0.0", tags: "automaui autosharp service");

        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/FakeService.dll"] = ServicePackageTestHelper.GetOrdinaryAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("FakeService", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions(), "FakeService.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingServiceMarker);
    }

    [Fact]
    public void Validate_MissingServiceImplementation_FailsWithMissingServiceImplementation()
    {
        var mockInspector = Substitute.For<ServicePackageAssemblyInspector>();
        mockInspector.Inspect(Arg.Any<Stream>(), Arg.Any<string>())
            .Returns(new ServiceAssemblyInspectionResult(
                "MockAssembly",
                HasValidMetadata: true,
                ReferencesAutoPackagesAbstractions: true,
                FoundAnyServiceMarker: true,
                FoundServiceImplementation: false,
                Services: Array.Empty<ServiceDescriptor>(),
                ContractValidationResults: Array.Empty<ServiceContractValidationResult>()));

        var validator = new ServicePackageValidator(mockInspector);
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("NoImplService", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/NoImplService.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("NoImplService", nuspec, files);
        var result = validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingServiceImplementation);
    }

    [Fact]
    public void Validate_UnsupportedContractVersion_FailsWithIncompatibleClassification()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("UnsupportedContractPackage", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/UnsupportedContractPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("UnsupportedContractPackage", nuspec, files);
        // Configure consumer to only support version "2.0" (while sample targets "1.0")
        var options = new ServicePackageValidationOptions
        {
            SupportedContractVersions = new HashSet<string> { "2.0" }
        };

        var result = _validator.Validate(stream, options, "UnsupportedContractPackage.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Incompatible, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.UnsupportedContractVersion);
    }

    [Fact]
    public void Validate_IncompatibleTargetFramework_FailsWithIncompatibleClassification()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("LegacyPackage", "1.0.0", targetFramework: "net472");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net472/LegacyPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("LegacyPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions { TargetFramework = "net10.0" }, "LegacyPackage.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Incompatible, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.IncompatibleTargetFramework);
    }

    [Fact]
    public void Validate_MissingTargetFramework_NoAssemblies_Fails()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("NoAssemblyPackage", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["content/readme.txt"] = new byte[] { 1, 2, 3 }
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("NoAssemblyPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions(), "NoAssemblyPackage.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingTargetFramework);
    }

    [Fact]
    public void Validate_MissingSdkDependency_FailsWithMissingSdkDependency()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("NoSdkDepPackage", "1.0.0", includeSdkDependency: false);
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/NoSdkDepPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("NoSdkDepPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions(), "NoSdkDepPackage.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingSdkDependency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingPackageIdentity_Fails(string invalidId)
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(invalidId, "1.0.0");
        using var stream = ServicePackageTestHelper.CreatePackageStream("Invalid", nuspec);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingPackageIdentity);
    }

    [Theory]
    [InlineData("Invalid..Id")]
    [InlineData("Invalid/Id")]
    [InlineData(".LeadingDot")]
    public void Validate_InvalidPackageIdentity_Fails(string invalidId)
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(invalidId, "1.0.0");
        using var stream = ServicePackageTestHelper.CreatePackageStream("Invalid", nuspec);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidPackageIdentity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingPackageVersion_Fails(string invalidVersion)
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("ValidPackage", invalidVersion);
        using var stream = ServicePackageTestHelper.CreatePackageStream("ValidPackage", nuspec);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingPackageVersion);
    }

    [Theory]
    [InlineData("not-a-version")]
    [InlineData("1.0.0.0.0")]
    [InlineData("v1.0.0")]
    public void Validate_InvalidPackageVersion_Fails(string invalidVersion)
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("ValidPackage", invalidVersion);
        using var stream = ServicePackageTestHelper.CreatePackageStream("ValidPackage", nuspec);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidPackageVersion);
    }

    [Fact]
    public void Validate_MissingNuspec_FailsWithCorrupted()
    {
        var memStream = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(memStream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            var entry = archive.CreateEntry("dummy.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("hello");
        }
        memStream.Position = 0;

        var result = _validator.Validate(memStream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Corrupted, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.MissingNuspec);
    }

    [Fact]
    public void Validate_MalformedNuspec_FailsWithCorrupted()
    {
        using var stream = ServicePackageTestHelper.CreatePackageStream("Malformed", "<invalid-xml<<<");
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Corrupted, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidNuspec);
    }

    [Fact]
    public void Validate_CorruptArchive_FailsWithCorrupted()
    {
        using var stream = new MemoryStream(new byte[] { 0, 1, 2, 3, 4, 5 });
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Corrupted, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.CorruptPackageArchive);
    }

    [Fact]
    public void Validate_NonExistentFile_FailsWithPackageNotFound()
    {
        var result = _validator.Validate("C:\\NonExistentPath\\FakePackage.1.0.0.nupkg");

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Corrupted, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.PackageNotFound);
    }

    [Fact]
    public void Validate_ConflictingDependencies_FailsWithConflictingDependencies()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(
            "ConflictPackage", "1.0.0",
            extraDependencies: new[]
            {
                "<dependency id=\"Newtonsoft.Json\" version=\"13.0.1\" />",
                "<dependency id=\"Newtonsoft.Json\" version=\"12.0.1\" />"
            });

        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/ConflictPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("ConflictPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.ConflictingDependencies);
    }

    [Fact]
    public void Validate_InvalidDependencyVersion_FailsWithInvalidDependencyVersion()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(
            "BadDepPackage", "1.0.0",
            extraDependencies: new[]
            {
                "<dependency id=\"Some.Dep\" version=\"[2.0.0, 1.0.0]\" />"
            });

        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/BadDepPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("BadDepPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidDependencyVersion);
    }

    [Fact]
    public void Validate_InvalidMetadata_DuplicateActions_FailsWithInvalidServiceMetadata()
    {
        var mockInspector = Substitute.For<ServicePackageAssemblyInspector>();
        var badDescriptor = new ServiceDescriptor("bad-service");
        var contractValidation = new ServiceContractValidationResult();
        contractValidation.AddError("SVC012", "Duplicate action identifier 'duplicate-id'");

        mockInspector.Inspect(Arg.Any<Stream>(), Arg.Any<string>())
            .Returns(new ServiceAssemblyInspectionResult(
                "MockAssembly",
                HasValidMetadata: true,
                ReferencesAutoPackagesAbstractions: true,
                FoundAnyServiceMarker: true,
                FoundServiceImplementation: true,
                Services: new[] { badDescriptor },
                ContractValidationResults: new[] { contractValidation }));

        var validator = new ServicePackageValidator(mockInspector);
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("DupActionPackage", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/DupActionPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("DupActionPackage", nuspec, files);
        var result = validator.Validate(stream, new ServicePackageValidationOptions());

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.InvalidServiceMetadata);
    }

    [Fact]
    public void Validate_ResourceSafetyLimits_ExceededEntries_Fails()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("LimitsPackage", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/LimitsPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("LimitsPackage", nuspec, files);
        var options = new ServicePackageValidationOptions
        {
            MaxEntryCount = 1 // Archive has 2 entries (.nuspec and .dll), limit is 1
        };

        var result = _validator.Validate(stream, options);

        Assert.False(result.IsValid);
        Assert.Equal(ServicePackageClassification.Invalid, result.Classification);
        Assert.Contains(result.Errors, e => e.Code == ServicePackageDiagnosticCodes.ResourceSafetyViolation);
    }

    [Fact]
    public void Validate_RequireMatchingServiceId_EmitsWarningWhenDiverging()
    {
        var nuspec = ServicePackageTestHelper.CreateValidNuspec("PackageNameDifferentFromService", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/PackageNameDifferentFromService.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("PackageNameDifferentFromService", nuspec, files);
        var options = new ServicePackageValidationOptions
        {
            RequireMatchingServiceId = true
        };

        var result = _validator.Validate(stream, options);

        // Service has Id "valid-test-service", package has Id "PackageNameDifferentFromService"
        Assert.Contains(result.Warnings, w => w.Code == ServicePackageDiagnosticCodes.InconsistentServiceIdentity);
    }

    [Fact]
    public void Validate_Safety_StaticInspectionNeverExecutesPluginCode()
    {
        // SampleSafetyTestService has static constructor and instance constructor
        SampleSafetyTestService.StaticConstructorWasInvoked = false;
        SampleSafetyTestService.InstanceConstructorWasInvoked = false;

        var nuspec = ServicePackageTestHelper.CreateValidNuspec("SafetyPackage", "1.0.0");
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/SafetyPackage.dll"] = ServicePackageTestHelper.GetCurrentAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("SafetyPackage", nuspec, files);
        var result = _validator.Validate(stream, new ServicePackageValidationOptions());

        // Validate succeeded
        Assert.True(result.IsValid, $"Validation failed: {string.Join("; ", result.Errors)}");

        // Crucial security invariant: Neither static ctor nor instance ctor was ever called!
        Assert.False(SampleSafetyTestService.StaticConstructorWasInvoked, "Static constructor was unexpectedly executed!");
        Assert.False(SampleSafetyTestService.InstanceConstructorWasInvoked, "Instance constructor was unexpectedly executed!");
    }

    [Fact]
    public void Validate_SampleTextServicePackage_ValidatesSuccessfully()
    {
        var repoRoot = ServicePackageTestHelper.FindRepoRoot();
        var samplePackagePath = Path.Combine(repoRoot, "artifacts", "packages", "SampleTextService.1.0.0.nupkg");
        if (!File.Exists(samplePackagePath))
        {
            samplePackagePath = Path.Combine(repoRoot, "TestResults", "Packages", "SampleTextService.1.0.0.nupkg");
        }

        if (File.Exists(samplePackagePath))
        {
            var result = _validator.Validate(samplePackagePath);
            Assert.True(result.IsValid, $"Validation failed: {string.Join("; ", result.Errors)}");
            Assert.Equal(ServicePackageClassification.Valid, result.Classification);
            Assert.NotNull(result.PackageMetadata);
            Assert.Equal("SampleTextService", result.PackageMetadata.PackageId);

            var textService = result.Services.FirstOrDefault(s => s.Id == "text-service");
            Assert.NotNull(textService);
            Assert.Equal("Text Processing Service", textService.DisplayName);
            Assert.Contains(textService.Actions!, a => a.Id == "to-upper");
            Assert.Contains(textService.Actions!, a => a.Id == "to-lower");
            Assert.Contains(textService.Actions!, a => a.Id == "reverse");
            Assert.Contains(textService.Actions!, a => a.Id == "format-greeting");
        }

        // Also validate in-memory package fixture built directly from the compiled SampleTextService.dll
        var nuspec = ServicePackageTestHelper.CreateValidNuspec(
            "SampleTextService", "1.0.0", "net10.0", includeSdkDependency: true);
        var files = new Dictionary<string, byte[]>
        {
            ["lib/net10.0/SampleTextService.dll"] = ServicePackageTestHelper.GetValidSampleAssemblyBytes()
        };

        using var stream = ServicePackageTestHelper.CreatePackageStream("SampleTextService", nuspec, files);
        var memResult = _validator.Validate(stream, new ServicePackageValidationOptions());
        Assert.True(memResult.IsValid);
        Assert.Equal(ServicePackageClassification.Valid, memResult.Classification);
        Assert.Contains(memResult.Services, s => s.Id == "text-service");
    }

    private static void RunDotnet(string arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"dotnet {arguments} failed with code {process.ExitCode}:\n{output}\n{error}");
    }
}

