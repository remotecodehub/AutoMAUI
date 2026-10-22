using AutoCore;

namespace AutoSerialization.Tests;

public class PackageFormatVersionTests
{
    [Fact]
    public void PackageFormatVersion_Current_EqualsV0_1()
    {
        Assert.Equal("0.1", PackageFormatVersion.Current);
        Assert.Equal(PackageFormatVersion.V0_1, PackageFormatVersion.Current);
    }

    [Fact]
    public void PackageFormatVersion_SupportedVersions_ContainsExpectedV0_1()
    {
        Assert.Single(PackageFormatVersion.SupportedVersions);
        Assert.Contains(PackageFormatVersion.V0_1, PackageFormatVersion.SupportedVersions);
    }

    [Theory]
    [InlineData("0.1", true)]
    [InlineData(" 0.1 ", true)]
    [InlineData("0.2", false)]
    [InlineData("1.0", false)]
    [InlineData("0.0", false)]
    [InlineData("99.0", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData("invalid", false)]
    [InlineData("0.1.0", false)]
    public void PackageFormatVersion_IsSupported_IdentifiesSupportedVersions(string? version, bool expected)
    {
        bool result = PackageFormatVersion.IsSupported(version);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("0.1", 0, 1)]
    [InlineData("0.0", 0, 0)]
    [InlineData("1.0", 1, 0)]
    [InlineData("10.20", 10, 20)]
    [InlineData("0.10", 0, 10)]
    [InlineData(" 0.1 ", 0, 1)]
    public void PackageFormatVersionNumber_TryParse_ValidCases_Succeeds(string text, int expectedMajor, int expectedMinor)
    {
        bool success = PackageFormatVersionNumber.TryParse(text, out var result);

        Assert.True(success);
        Assert.Equal(expectedMajor, result.Major);
        Assert.Equal(expectedMinor, result.Minor);
        Assert.Equal($"{expectedMajor}.{expectedMinor}", result.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("0.1.0")]
    [InlineData("1.0.0.0")]
    [InlineData("01.1")]
    [InlineData("1.01")]
    [InlineData("-1.0")]
    [InlineData("1.-1")]
    [InlineData("v0.1")]
    [InlineData("0.1-beta")]
    [InlineData("abc")]
    [InlineData("alpha.1")]
    [InlineData(".1")]
    [InlineData("1.")]
    public void PackageFormatVersionNumber_TryParse_InvalidCases_Fails(string? text)
    {
        bool success = PackageFormatVersionNumber.TryParse(text, out var result);

        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void PackageFormatVersionNumber_Parse_ValidString_ReturnsVersion()
    {
        var v = PackageFormatVersionNumber.Parse("2.5");
        Assert.Equal(2, v.Major);
        Assert.Equal(5, v.Minor);
    }

    [Fact]
    public void PackageFormatVersionNumber_Parse_InvalidString_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => PackageFormatVersionNumber.Parse("invalid"));
    }

    [Fact]
    public void PackageFormatVersionNumber_NumericalComparisons_DoNotUseLexicographicOrdering()
    {
        var v09 = PackageFormatVersionNumber.Parse("0.9");
        var v010 = PackageFormatVersionNumber.Parse("0.10");

        // Numerically 0.9 < 0.10 (whereas lexicographically "0.9" > "0.10")
        Assert.True(v09 < v010);
        Assert.True(v09 <= v010);
        Assert.False(v09 > v010);
        Assert.False(v09 >= v010);
        Assert.True(v09.CompareTo(v010) < 0);

        var v01 = PackageFormatVersionNumber.Parse("0.1");
        var v02 = PackageFormatVersionNumber.Parse("0.2");
        Assert.True(v01 < v02);

        var v10 = PackageFormatVersionNumber.Parse("1.0");
        Assert.True(v02 < v10);

        var v00 = PackageFormatVersionNumber.Parse("0.0");
        Assert.True(v00 < v01);
    }

    [Fact]
    public void CheckCompatibility_CurrentSupportedVersion_ReturnsSupported()
    {
        var result = PackageFormatVersion.CheckCompatibility("0.1");

        Assert.Equal(PackageFormatCompatibilityStatus.Supported, result.Status);
        Assert.True(result.IsCompatible);
        Assert.Null(result.Diagnostic);
        Assert.NotNull(result.ParsedVersion);
        Assert.Equal(0, result.ParsedVersion.Value.Major);
        Assert.Equal(1, result.ParsedVersion.Value.Minor);
    }

    [Fact]
    public void CheckCompatibility_SupportedVersionWithWhitespace_ReturnsSupported()
    {
        var result = PackageFormatVersion.CheckCompatibility(" 0.1 ");

        Assert.Equal(PackageFormatCompatibilityStatus.Supported, result.Status);
        Assert.True(result.IsCompatible);
        Assert.Null(result.Diagnostic);
    }

    [Fact]
    public void CheckCompatibility_FutureVersion_ReturnsUnsupportedFuture_WithPKG014()
    {
        var result = PackageFormatVersion.CheckCompatibility("0.2", path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, result.Status);
        Assert.False(result.IsCompatible);
        Assert.False(result.CanMigrate);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, result.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, result.Diagnostic.Severity);
        Assert.Equal("index.json", result.Diagnostic.Path);
        Assert.Contains("0.2", result.Diagnostic.Message);
        Assert.Contains("0.1", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_MajorFutureVersion_ReturnsUnsupportedFuture_WithPKG014()
    {
        var result = PackageFormatVersion.CheckCompatibility("1.0");

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, result.Status);
        Assert.False(result.IsCompatible);
        Assert.False(result.CanMigrate);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, result.Diagnostic.Code);
        Assert.Contains("1.0", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_OlderVersion_WithoutMigrator_ReturnsUnsupportedOlder_WithPKG016()
    {
        var result = PackageFormatVersion.CheckCompatibility("0.0", path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, result.Status);
        Assert.False(result.IsCompatible);
        Assert.False(result.CanMigrate);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, result.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, result.Diagnostic.Severity);
        Assert.Equal("index.json", result.Diagnostic.Path);
        Assert.Contains("0.0", result.Diagnostic.Message);
        Assert.Contains("no migration available", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_OlderVersion_WithApplicableMigrator_IdentifiesAvailableMigration()
    {
        var migrator = new TestMigrator("0.0", "0.1");

        var result = PackageFormatVersion.CheckCompatibility("0.0", migrators: new[] { migrator }, path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, result.Status);
        Assert.False(result.IsCompatible);
        Assert.True(result.CanMigrate);
        Assert.Equal("0.1", result.MigrationTargetVersion);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, result.Diagnostic.Code);
        Assert.Contains("available migration", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_FutureVersion_NeverConsidersMigrationBackward()
    {
        // Even if an incorrect migrator claims to migrate 1.0 to 0.1, future versions cannot be migrated backward
        var migrator = new TestMigrator("1.0", "0.1");

        var result = PackageFormatVersion.CheckCompatibility("1.0", migrators: new[] { migrator });

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, result.Status);
        Assert.False(result.CanMigrate);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, result.Diagnostic!.Code);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.1.0")]
    [InlineData("1")]
    [InlineData("01.1")]
    [InlineData("-1.0")]
    public void CheckCompatibility_MalformedVersion_ReturnsInvalidOrUnknown_WithPKG015(string malformed)
    {
        var result = PackageFormatVersion.CheckCompatibility(malformed, path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.InvalidOrUnknown, result.Status);
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersion, result.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, result.Diagnostic.Severity);
        Assert.Equal("index.json", result.Diagnostic.Path);
        Assert.Contains(malformed, result.Diagnostic.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CheckCompatibility_MissingOrEmpty_ReturnsInvalidOrUnknown_WithPKG013(string? empty)
    {
        var result = PackageFormatVersion.CheckCompatibility(empty, path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.InvalidOrUnknown, result.Status);
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.MissingFormatVersion, result.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, result.Diagnostic.Severity);
    }

    [Fact]
    public void CheckCompatibility_SupportedVersionsEvaluation_DoesNotDependOnOrder()
    {
        var supportedReversed = new[] { "0.3", "0.2", "0.1" };
        var supportedSorted = new[] { "0.1", "0.2", "0.3" };

        var resRev = PackageFormatPolicy.CheckCompatibility("0.2", supportedReversed);
        var resSort = PackageFormatPolicy.CheckCompatibility("0.2", supportedSorted);

        Assert.Equal(PackageFormatCompatibilityStatus.Supported, resRev.Status);
        Assert.Equal(PackageFormatCompatibilityStatus.Supported, resSort.Status);

        var futureRev = PackageFormatPolicy.CheckCompatibility("0.4", supportedReversed);
        var futureSort = PackageFormatPolicy.CheckCompatibility("0.4", supportedSorted);

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, futureRev.Status);
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, futureSort.Status);

        var olderRev = PackageFormatPolicy.CheckCompatibility("0.0", supportedReversed);
        var olderSort = PackageFormatPolicy.CheckCompatibility("0.0", supportedSorted);

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, olderRev.Status);
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, olderSort.Status);
    }

    [Fact]
    public void CheckCompatibility_NonContiguousSupportedVersions_CorrectlyClassifiesAllRanges()
    {
        var nonContiguous = new[] { "0.1", "0.3" };

        // 0.1: Supported
        var res01 = PackageFormatPolicy.CheckCompatibility("0.1", nonContiguous, path: "index.json");
        Assert.Equal(PackageFormatCompatibilityStatus.Supported, res01.Status);
        Assert.True(res01.IsCompatible);
        Assert.Null(res01.Diagnostic);

        // 0.2: Intermediate unsupported between 0.1 and 0.3
        var res02 = PackageFormatPolicy.CheckCompatibility("0.2", nonContiguous, path: "index.json");
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedIntermediate, res02.Status);
        Assert.False(res02.IsCompatible);
        Assert.False(res02.CanMigrate);
        Assert.NotNull(res02.Diagnostic);
        Assert.Equal(DiagnosticCodes.UnsupportedIntermediateFormatVersion, res02.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, res02.Diagnostic.Severity);
        Assert.Equal("index.json", res02.Diagnostic.Path);
        Assert.Contains("0.2", res02.Diagnostic.Message);
        Assert.Contains("0.1, 0.3", res02.Diagnostic.Message);

        // 0.3: Supported
        var res03 = PackageFormatPolicy.CheckCompatibility("0.3", nonContiguous, path: "index.json");
        Assert.Equal(PackageFormatCompatibilityStatus.Supported, res03.Status);
        Assert.True(res03.IsCompatible);
        Assert.Null(res03.Diagnostic);

        // 0.4: Future exceeding max supported (0.3)
        var res04 = PackageFormatPolicy.CheckCompatibility("0.4", nonContiguous, path: "index.json");
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, res04.Status);
        Assert.False(res04.IsCompatible);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, res04.Diagnostic!.Code);

        // 0.0: Older preceding min supported (0.1)
        var res00 = PackageFormatPolicy.CheckCompatibility("0.0", nonContiguous, path: "index.json");
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, res00.Status);
        Assert.False(res00.IsCompatible);
        Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, res00.Diagnostic!.Code);
    }

    [Fact]
    public void CheckCompatibility_IntermediateVersion_NeverTreatedAsOlderMigratable()
    {
        var nonContiguous = new[] { "0.1", "0.3" };
        var migrator = new TestMigrator("0.2", "0.3");

        var result = PackageFormatPolicy.CheckCompatibility("0.2", nonContiguous, migrators: new[] { migrator });

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedIntermediate, result.Status);
        Assert.False(result.IsCompatible);
        Assert.False(result.CanMigrate);
        Assert.Null(result.MigrationTargetVersion);
        Assert.Equal(DiagnosticCodes.UnsupportedIntermediateFormatVersion, result.Diagnostic!.Code);
    }

    [Fact]
    public void CheckCompatibility_EmptySupportedVersions_ReturnsInvalidConfiguration()
    {
        var result = PackageFormatPolicy.CheckCompatibility("0.1", Array.Empty<string>(), path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.InvalidConfiguration, result.Status);
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, result.Diagnostic.Code);
        Assert.Equal(DiagnosticSeverity.Error, result.Diagnostic.Severity);
        Assert.Contains("cannot be empty", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_OnlyMalformedSupportedVersions_ReturnsInvalidConfiguration()
    {
        var result = PackageFormatPolicy.CheckCompatibility("0.1", new[] { "invalid", "bad.version" }, path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.InvalidConfiguration, result.Status);
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, result.Diagnostic.Code);
        Assert.Contains("invalid", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_MixedValidAndMalformedSupportedVersions_ReturnsInvalidConfiguration()
    {
        var result = PackageFormatPolicy.CheckCompatibility("0.1", new[] { "0.1", "invalid" }, path: "index.json");

        Assert.Equal(PackageFormatCompatibilityStatus.InvalidConfiguration, result.Status);
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, result.Diagnostic.Code);
        Assert.Contains("invalid", result.Diagnostic.Message);
    }

    [Fact]
    public void CheckCompatibility_DuplicateSupportedVersions_DeduplicatesWithoutAlteringSemantics()
    {
        var withDuplicates = new[] { "0.1", "0.1", "0.3", "0.3" };

        var res01 = PackageFormatPolicy.CheckCompatibility("0.1", withDuplicates);
        var res02 = PackageFormatPolicy.CheckCompatibility("0.2", withDuplicates);
        var res03 = PackageFormatPolicy.CheckCompatibility("0.3", withDuplicates);

        Assert.Equal(PackageFormatCompatibilityStatus.Supported, res01.Status);
        Assert.True(res01.IsCompatible);

        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedIntermediate, res02.Status);
        Assert.False(res02.IsCompatible);

        Assert.Equal(PackageFormatCompatibilityStatus.Supported, res03.Status);
        Assert.True(res03.IsCompatible);
    }

    [Fact]
    public void CheckCompatibility_OutOfOrderSupportedVersions_ProducesIdenticalResults()
    {
        var ordered = new[] { "0.1", "0.3" };
        var reversed = new[] { "0.3", "0.1" };

        string[] testVersions = { "0.0", "0.1", "0.2", "0.3", "0.4" };
        foreach (var v in testVersions)
        {
            var resOrdered = PackageFormatPolicy.CheckCompatibility(v, ordered);
            var resReversed = PackageFormatPolicy.CheckCompatibility(v, reversed);

            Assert.Equal(resOrdered.Status, resReversed.Status);
            Assert.Equal(resOrdered.IsCompatible, resReversed.IsCompatible);
            Assert.Equal(resOrdered.Diagnostic?.Code, resReversed.Diagnostic?.Code);
        }
    }

    [Fact]
    public void EvaluateProducerConsumer_ScenarioA_SameSupportedVersion_IsCompatible()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "0.1",
            consumerSupportedVersions: new[] { "0.1" });

        Assert.True(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.Supported, result.Status);
        Assert.Null(result.Diagnostic);
    }

    [Fact]
    public void EvaluateProducerConsumer_ScenarioB_ProducerFutureVersion_IsIncompatible()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "0.2",
            consumerSupportedVersions: new[] { "0.1" });

        Assert.False(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedFuture, result.Status);
        Assert.Equal(DiagnosticCodes.UnsupportedFormatVersion, result.Diagnostic!.Code);
    }

    [Fact]
    public void EvaluateProducerConsumer_ScenarioC_ProducerOlderVersion_WithoutMigration_IsIncompatible()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "0.0",
            consumerSupportedVersions: new[] { "0.1" });

        Assert.False(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedOlder, result.Status);
        Assert.Equal(DiagnosticCodes.UnsupportedOlderFormatVersion, result.Diagnostic!.Code);
    }

    [Fact]
    public void EvaluateProducerConsumer_ScenarioD_ProducerInvalidVersion_IsIncompatible()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "invalid",
            consumerSupportedVersions: new[] { "0.1" });

        Assert.False(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.InvalidOrUnknown, result.Status);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersion, result.Diagnostic!.Code);
    }

    [Fact]
    public void EvaluateProducerConsumer_Scenario_IntermediateVersion_IsIncompatible()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "0.2",
            consumerSupportedVersions: new[] { "0.1", "0.3" });

        Assert.False(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.UnsupportedIntermediate, result.Status);
        Assert.Equal(DiagnosticCodes.UnsupportedIntermediateFormatVersion, result.Diagnostic!.Code);
    }

    [Fact]
    public void EvaluateProducerConsumer_Scenario_InvalidConfiguration_ReturnsInvalidConfiguration()
    {
        var result = PackageFormatPolicy.EvaluateProducerConsumer(
            producerVersion: "0.1",
            consumerSupportedVersions: Array.Empty<string>());

        Assert.False(result.IsCompatible);
        Assert.Equal(PackageFormatCompatibilityStatus.InvalidConfiguration, result.Status);
        Assert.Equal(DiagnosticCodes.InvalidFormatVersionConfiguration, result.Diagnostic!.Code);
    }

    [Fact]
    public void PackageMigrationResult_Succeeded_SetsPropertiesCorrectly()
    {
        string rawJson = """{ "formatVersion": "0.1" }""";
        var result = PackageMigrationResult.Succeeded("0.0", "0.1", rawJson);

        Assert.True(result.Success);
        Assert.Equal("0.0", result.SourceVersion);
        Assert.Equal("0.1", result.TargetVersion);
        Assert.Equal(rawJson, result.MigratedIndexJson);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void PackageMigrationResult_Failed_SetsDiagnosticsCorrectly()
    {
        var result = PackageMigrationResult.Failed("0.0", "0.1", DiagnosticCodes.InvalidIndexJson, "Transformation error", "index.json");

        Assert.False(result.Success);
        Assert.Equal("0.0", result.SourceVersion);
        Assert.Equal("0.1", result.TargetVersion);
        Assert.Null(result.MigratedIndexJson);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal(DiagnosticCodes.InvalidIndexJson, diag.Code);
        Assert.Equal("Transformation error", diag.Message);
        Assert.Equal("index.json", diag.Path);
    }

    [Fact]
    public void Migration_IsNonDestructive_PreservesOriginalDocument()
    {
        string original = """{ "formatVersion": "0.0", "title": "Original" }""";
        var migrator = new TestMigrator("0.0", "0.1");

        var migration = migrator.Migrate(original);

        Assert.True(migration.Success);
        Assert.Contains("\"formatVersion\": \"0.1\"", migration.MigratedIndexJson);
        // Original string unmodified
        Assert.Contains("\"formatVersion\": \"0.0\"", original);
    }

    private sealed class TestMigrator : IPackageFormatMigrator
    {
        public string SourceVersion { get; }
        public string TargetVersion { get; }

        public TestMigrator(string sourceVersion, string targetVersion)
        {
            SourceVersion = sourceVersion;
            TargetVersion = targetVersion;
        }

        public bool CanMigrate(string? sourceVersion, string? targetVersion) =>
            string.Equals(sourceVersion, SourceVersion, StringComparison.Ordinal) &&
            string.Equals(targetVersion, TargetVersion, StringComparison.Ordinal);

        public PackageMigrationResult Migrate(string sourceIndexJson)
        {
            string migrated = sourceIndexJson.Replace($"\"formatVersion\": \"{SourceVersion}\"", $"\"formatVersion\": \"{TargetVersion}\"");
            return PackageMigrationResult.Succeeded(SourceVersion, TargetVersion, migrated);
        }
    }
}

