using AutoCore;

namespace AutoSerialization.Tests;

public class PackagePathHelperTests
{
    [Theory]
    [InlineData("index.json", "index.json")]
    [InlineData("automation/graph.json", "automation/graph.json")]
    [InlineData(@"automation\graph.json", "automation/graph.json")]
    [InlineData(@"assets\images\logo.png", "assets/images/logo.png")]
    [InlineData("automation/scripts/test.cs", "automation/scripts/test.cs")]
    [InlineData("config/settings.json", "config/settings.json")]
    public void ValidateAndNormalizePath_ValidPaths_ReturnsNormalizedPath(string raw, string expected)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.True(isValid);
        Assert.Equal(expected, normalized);
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("/index.json")]
    [InlineData(@"\index.json")]
    [InlineData("/automation/graph.json")]
    [InlineData(@"\automation\graph.json")]
    public void ValidateAndNormalizePath_AbsolutePaths_ReturnsUnsafePathAbsoluteError(string raw)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathAbsolute);
    }

    [Theory]
    [InlineData("C:index.json")]
    [InlineData(@"C:\index.json")]
    [InlineData("D:/automation/graph.json")]
    [InlineData(@"z:\temp\foo")]
    public void ValidateAndNormalizePath_DriveQualifiedPaths_ReturnsUnsafePathDriveQualifiedError(string raw)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathDriveQualified);
    }

    [Theory]
    [InlineData(@"\\server\share\index.json")]
    [InlineData("//server/share/index.json")]
    public void ValidateAndNormalizePath_UncPaths_ReturnsUnsafePathUncError(string raw)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathUnc);
    }

    [Theory]
    [InlineData("../index.json")]
    [InlineData(@"..\index.json")]
    [InlineData("automation/../../index.json")]
    [InlineData("a/../b.txt")]
    [InlineData("a/b/../../../c.txt")]
    public void ValidateAndNormalizePath_DirectoryTraversal_ReturnsUnsafePathTraversalError(string raw)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathTraversal);
    }

    [Theory]
    [InlineData("./index.json")]
    [InlineData("automation/./graph.json")]
    [InlineData("automation//graph.json")]
    [InlineData(@"automation\\graph.json")]
    [InlineData("   ")]
    [InlineData("")]
    public void ValidateAndNormalizePath_InvalidSegments_ReturnsUnsafePathInvalidSegmentError(string raw)
    {
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathInvalidSegment);
    }

    [Fact]
    public void ValidateAndNormalizePath_NullCharacter_ReturnsUnsafePathInvalidSegmentError()
    {
        string raw = "automation\0/graph.json";
        bool isValid = PackagePathHelper.ValidateAndNormalizePath(raw, out var normalized, out var diagnostics);

        Assert.False(isValid);
        Assert.Null(normalized);
        Assert.Contains(diagnostics, d => d.Code == DiagnosticCodes.UnsafePathInvalidSegment);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("automation/", true)]
    [InlineData(@"automation\", true)]
    [InlineData("automation/graph.json", false)]
    [InlineData("README.md", false)]
    public void IsDirectoryEntry_IdentifiesDirectoriesCorrectly(string? raw, bool expected)
    {
        bool isDir = PackagePathHelper.IsDirectoryEntry(raw!);
        Assert.Equal(expected, isDir);
    }
}

