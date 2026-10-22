using AutoCore;

namespace AutoSerialization.Tests;

public class PackageValidationResultTests
{
    [Fact]
    public void Success_CreatesValidResult_WithEmptyDiagnostics()
    {
        var result = PackageValidationResult.Success();

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Infos);
    }

    [Fact]
    public void Failure_CreatesInvalidResult_WithProvidedDiagnostic()
    {
        var result = PackageValidationResult.Failure(
            DiagnosticCodes.ArchiveNotFound,
            "Package not found.",
            "path/to/archive.zip");

        Assert.False(result.IsValid);
        Assert.Single(result.Diagnostics);
        var err = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.ArchiveNotFound, err.Code);
        Assert.Equal("Package not found.", err.Message);
        Assert.Equal("path/to/archive.zip", err.Path);
    }

    [Fact]
    public void Failure_WithDiagnosticsCollection_CreatesFailedResult()
    {
        var diags = new[] { new PackageDiagnostic("CODE", "Msg", DiagnosticSeverity.Error) };
        var result = PackageValidationResult.Failure(diags);
        Assert.False(result.IsValid);
        Assert.Single(result.Errors);
    }

    [Fact]
    public void AddDiagnostic_AddsToCollection()
    {
        var result = new PackageValidationResult();
        var diag = new PackageDiagnostic("CODE", "Message", DiagnosticSeverity.Info);
        result.AddDiagnostic(diag);
        Assert.Contains(diag, result.Diagnostics);
    }

    [Fact]
    public void AddWarning_KeepsResultValid_PopulatesWarnings()
    {
        var result = new PackageValidationResult();
        result.AddWarning("WARN01", "A warning occurred.", "some/file.txt");

        Assert.True(result.IsValid);
        Assert.Single(result.Diagnostics);
        Assert.Empty(result.Errors);
        var warn = Assert.Single(result.Warnings);
        Assert.Equal("WARN01", warn.Code);
        Assert.Equal(DiagnosticSeverity.Warning, warn.Severity);
        Assert.Equal("A warning occurred.", warn.Message);
        Assert.Equal("some/file.txt", warn.Path);
    }

    [Fact]
    public void AddInfo_KeepsResultValid_PopulatesInfos()
    {
        var result = new PackageValidationResult();
        result.AddInfo("INFO01", "Information message.", "readme.md");

        Assert.True(result.IsValid);
        Assert.Single(result.Diagnostics);
        Assert.Empty(result.Errors);
        var info = Assert.Single(result.Infos);
        Assert.Equal("INFO01", info.Code);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Equal("Information message.", info.Message);
    }

    [Fact]
    public void PackageDiagnostic_ToString_FormatsCorrectlyWithAndWithoutPath()
    {
        var withPath = new PackageDiagnostic(DiagnosticCodes.MissingIndexJson, "Manifest missing", DiagnosticSeverity.Error, "index.json");
        var withoutPath = new PackageDiagnostic(DiagnosticCodes.ArchiveEmpty, "Archive empty", DiagnosticSeverity.Error);

        string strWithPath = withPath.ToString();
        string strWithoutPath = withoutPath.ToString();

        Assert.Equal("Error (PKG010) [index.json]: Manifest missing", strWithPath);
        Assert.Equal("Error (PKG003): Archive empty", strWithoutPath);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("0.1", true)]
    [InlineData(" 0.1 ", true)]
    [InlineData("0.2", false)]
    [InlineData("1.0", false)]
    public void PackageFormatVersion_IsSupported_IdentifiesSupportedVersions(string? version, bool expected)
    {
        bool supported = PackageFormatVersion.IsSupported(version);
        Assert.Equal(expected, supported);
    }

    [Fact]
    public void PackageValidationException_Constructors_ExposePropertiesAndFormatMessage()
    {
        var result = PackageValidationResult.Failure(DiagnosticCodes.InvalidIndexJson, "Invalid JSON.");
        var ex1 = new PackageValidationException(result);
        var ex2 = new PackageValidationException("Custom validation failed", result);

        Assert.Same(result, ex1.ValidationResult);
        Assert.Contains("PKG011", ex1.Message);
        Assert.Contains("Invalid JSON.", ex1.Message);

        Assert.Same(result, ex2.ValidationResult);
        Assert.Equal("Custom validation failed", ex2.Message);
    }
}
