using AutoMAUI.Server.Domain.Manifests;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Unit tests for Stage 08 manifest Domain entities, strict SemVer 2.0.0 precedence,
/// immutable version history, lifecycle transitions, and ownership normalization.
/// </summary>
public sealed class ManifestDomainTests
{
    /// <summary>
    /// Verifies strict SemVer 2.0.0 parsing accepts valid versions and rejects invalid formats.
    /// </summary>
    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("0.4.0", true)]
    [InlineData("2.1.3-alpha.1", true)]
    [InlineData("1.0.0-beta.2+build.123", true)]
    [InlineData("01.0.0", false)]
    [InlineData("1.0", false)]
    [InlineData("1.0.0-01", false)]
    [InlineData("v1.0.0", false)]
    [InlineData("", false)]
    public void SemanticVersion_TryParse_EnforcesStrictSemVer200(string raw, bool expected)
    {
        var ok = SemanticVersion.TryParse(raw, out var parsed);
        Assert.Equal(expected, ok);
        if (expected)
        {
            Assert.Equal(raw, parsed.Raw);
        }
    }

    /// <summary>
    /// Verifies SemVer 2.0.0 precedence ordering including pre-release vs release and build metadata equality.
    /// </summary>
    [Fact]
    public void SemanticVersion_CompareTo_FollowsSemVer200Precedence()
    {
        var v1Alpha = SemanticVersion.Parse("1.0.0-alpha");
        var v1Alpha1 = SemanticVersion.Parse("1.0.0-alpha.1");
        var v1AlphaBeta = SemanticVersion.Parse("1.0.0-alpha.beta");
        var v1Beta = SemanticVersion.Parse("1.0.0-beta");
        var v1Release = SemanticVersion.Parse("1.0.0");
        var v1Build = SemanticVersion.Parse("1.0.0+build.42");
        var v1Patch = SemanticVersion.Parse("1.0.1");

        Assert.True(v1Alpha < v1Alpha1);
        Assert.True(v1Alpha1 < v1AlphaBeta);
        Assert.True(v1AlphaBeta < v1Beta);
        Assert.True(v1Beta < v1Release);
        Assert.Equal(0, v1Release.CompareTo(v1Build));
        Assert.True(v1Release < v1Patch);
    }

    /// <summary>
    /// Verifies manifest creation, monotonic version updates, downgrade/duplicate rejection, and immutable history.
    /// </summary>
    [Fact]
    public void Registration_EnforcesMonotonicVersionsAndPreservesImmutableHistory()
    {
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var reg = CreateSampleRegistration("remotecodehub.sample.pack", "Tenant-A", "1.0.0", now);

        Assert.Equal("remotecodehub.sample.pack", reg.ManifestId);
        Assert.Equal("tenant-a", reg.OwnerScope);
        Assert.Equal(ManifestLifecycleStatus.Active, reg.Status);
        Assert.Equal(1, reg.ConcurrencyVersion);
        Assert.Single(reg.Versions);

        // Monotonic upgrade succeeds.
        var v11 = reg.RegisterNewVersion(
            "remotecodehub.sample.pack",
            "1.1.0",
            "1.0.0",
            "automaui.custom-action.manifest",
            "Sample Pack v1.1",
            "Updated description",
            "RemoteCodeHub",
            "MIT",
            null,
            reg.LatestVersion.Package with { Version = "1.1.0" },
            reg.LatestVersion.Compatibility,
            [],
            reg.LatestVersion.Actions,
            null,
            "{\"version\":\"1.1.0\"}",
            "0.4.0",
            now.AddMinutes(5),
            "tester");

        Assert.Equal("1.1.0", v11.Version);
        Assert.Equal("1.1.0", reg.CurrentVersion);
        Assert.Equal(2, reg.Versions.Count);
        Assert.Equal("1.0.0", reg.Versions[0].Version);
        Assert.Equal("{\"version\":\"1.0.0\"}", reg.Versions[0].RawManifestJson);
        Assert.Equal(2, reg.ConcurrencyVersion);

        // Duplicate version rejected.
        Assert.Throws<ManifestDomainException>(() => reg.RegisterNewVersion(
            "remotecodehub.sample.pack", "1.1.0", "1.0.0", "automaui.custom-action.manifest",
            "Dup", "Dup", "RemoteCodeHub", null, null,
            reg.LatestVersion.Package, reg.LatestVersion.Compatibility, [], reg.LatestVersion.Actions,
            null, "{}", "0.4.0", now.AddMinutes(6), "tester"));

        // Downgrade rejected.
        Assert.Throws<ManifestDomainException>(() => reg.RegisterNewVersion(
            "remotecodehub.sample.pack", "1.0.5", "1.0.0", "automaui.custom-action.manifest",
            "Downgrade", "Downgrade", "RemoteCodeHub", null, null,
            reg.LatestVersion.Package, reg.LatestVersion.Compatibility, [], reg.LatestVersion.Actions,
            null, "{}", "0.4.0", now.AddMinutes(7), "tester"));

        // ManifestId mismatch rejected.
        Assert.Throws<ManifestDomainException>(() => reg.RegisterNewVersion(
            "other.pack.id", "2.0.0", "1.0.0", "automaui.custom-action.manifest",
            "WrongId", "WrongId", "RemoteCodeHub", null, null,
            reg.LatestVersion.Package, reg.LatestVersion.Compatibility, [], reg.LatestVersion.Actions,
            null, "{}", "0.4.0", now.AddMinutes(8), "tester"));
    }

    /// <summary>
    /// Verifies deactivation does not get implicitly reversed by registering a new version,
    /// and removal preserves historical versions while blocking further mutations.
    /// </summary>
    [Fact]
    public void LifecycleTransitions_PreserveDeactivatedStateOnUpdateAndRetainVersionsOnRemoval()
    {
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var reg = CreateSampleRegistration("remotecodehub.lifecycle.pack", "default", "1.0.0", now);

        reg.Deactivate(now.AddMinutes(1));
        Assert.Equal(ManifestLifecycleStatus.Deactivated, reg.Status);
        Assert.NotNull(reg.DeactivatedAtUtc);

        // Double deactivation is rejected.
        Assert.Throws<ManifestDomainException>(() => reg.Deactivate(now.AddMinutes(2)));

        // Updating a deactivated manifest appends a new version but keeps Status == Deactivated.
        reg.RegisterNewVersion(
            "remotecodehub.lifecycle.pack", "1.1.0", "1.0.0", "automaui.custom-action.manifest",
            "Updated while deactivated", "Desc", "RemoteCodeHub", null, null,
            reg.LatestVersion.Package with { Version = "1.1.0" },
            reg.LatestVersion.Compatibility, [], reg.LatestVersion.Actions,
            null, "{\"version\":\"1.1.0\"}", "0.4.0", now.AddMinutes(3), "tester");

        Assert.Equal(ManifestLifecycleStatus.Deactivated, reg.Status);
        Assert.Equal(2, reg.Versions.Count);

        // Removing transitions to Removed while keeping both immutable versions.
        reg.Remove(now.AddMinutes(4));
        Assert.Equal(ManifestLifecycleStatus.Removed, reg.Status);
        Assert.NotNull(reg.RemovedAtUtc);
        Assert.Equal(2, reg.Versions.Count);

        // Removed manifest cannot accept updates, deactivation, or second removal.
        Assert.Throws<ManifestDomainException>(() => reg.Remove(now.AddMinutes(5)));
        Assert.Throws<ManifestDomainException>(() => reg.Deactivate(now.AddMinutes(5)));
        Assert.Throws<ManifestDomainException>(() => reg.RegisterNewVersion(
            "remotecodehub.lifecycle.pack", "2.0.0", "1.0.0", "automaui.custom-action.manifest",
            "After remove", "Desc", "RemoteCodeHub", null, null,
            reg.LatestVersion.Package, reg.LatestVersion.Compatibility, [], reg.LatestVersion.Actions,
            null, "{}", "0.4.0", now.AddMinutes(6), "tester"));
    }

    /// <summary>
    /// Creates a minimal valid domain registration for unit tests.
    /// </summary>
    private static CustomActionManifestRegistration CreateSampleRegistration(
        string manifestId,
        string ownerScope,
        string version,
        DateTimeOffset now)
    {
        var pkg = new ManifestPackageMetadata(
            "RemoteCodeHub.Sample",
            version,
            "dotnet-nuget",
            "dotnet-11",
            "csharp",
            "server-hosted",
            ["windows-x64"],
            "11.0.100",
            null,
            new string('a', 64),
            null,
            "dotnet-assembly-type",
            "RemoteCodeHub.Sample.Handler",
            null,
            true);

        var compat = new ManifestCompatibilityMetadata("0.4.0", null, "v1", ["windows-x64"]);
        var action = new ManifestActionDescriptor(
            "sample.ping",
            "Sample Ping",
            "Sample action.",
            "network",
            "http-rest",
            "server-hosted",
            "RemoteCodeHub.Sample",
            "Handler",
            [],
            [],
            ["network.http.allowlisted"],
            null,
            null,
            null,
            null,
            []);

        return CustomActionManifestRegistration.Create(
            manifestId,
            ownerScope,
            version,
            "1.0.0",
            "automaui.custom-action.manifest",
            "Sample Pack",
            "Sample description.",
            "RemoteCodeHub",
            "MIT",
            null,
            pkg,
            compat,
            [],
            [action],
            null,
            $"{{\"version\":\"{version}\"}}",
            "0.4.0",
            now,
            "tester");
    }
}
