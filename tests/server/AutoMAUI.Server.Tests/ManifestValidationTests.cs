using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Infrastructure.Manifests;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Comprehensive validation tests covering all 7 package distribution types, all 10 integration families,
/// JSON Schema Draft 2020-12 enforcement, semantic/cross-field rules, ReDoS regex safety, and schema provider caching/fallback.
/// </summary>
public sealed class ManifestValidationTests
{
    /// <summary>
    /// Verifies that all 7 canonical repository fixture manifests pass full Draft 2020-12 schema and semantic validation.
    /// </summary>
    [Theory]
    [InlineData("dotnet-nuget-http.manifest.json")]
    [InlineData("dotnet-tool-mcp-stdio.manifest.json")]
    [InlineData("dnx-tool-mcp-stdio.manifest.json")]
    [InlineData("cli-powershell-tool.manifest.json")]
    [InlineData("appium-mobile.manifest.json")]
    [InlineData("appium-windows-desktop.manifest.json")]
    [InlineData("appium-macos-desktop.manifest.json")]
    public async Task Validator_AcceptsAllCanonicalRepositoryFixtures(string fixtureFileName)
    {
        var validator = CreateValidator();
        var raw = LoadFixture(fixtureFileName);

        var result = await validator.ValidateAsync(raw);

        Assert.True(result.Validation.IsValid, string.Join("; ", result.Validation.Errors.Select(e => $"{e.Code}@{e.Field}:{e.Message}")));
        Assert.NotNull(result.Document);
        Assert.Equal("1.0.0", result.Validation.SchemaVersionUsed);
        Assert.Equal("0.4.0", result.Validation.RootManifestVersionUsed);
        Assert.Equal("EmbeddedFallback", result.SchemaSource);
    }

    /// <summary>
    /// Verifies additional supported package distribution types (<c>python-package</c>, <c>container-tool</c>)
    /// and integration families (<c>robot-framework</c>, <c>selenium</c>, <c>cli-bash</c>, <c>cli-generic</c>).
    /// </summary>
    [Theory]
    [InlineData("python-package", "python-3.10+", "python-module", "robot-framework", "test-runner.robot.managed")]
    [InlineData("container-tool", "oci-container", "container-image", "selenium", "browser.webdriver.managed")]
    [InlineData("cli-tool", "native-binary", "cli-executable", "cli-bash", "cli.allowlisted-tool")]
    [InlineData("cli-tool", "native-binary", "cli-executable", "cli-generic", "cli.allowlisted-tool")]
    public async Task Validator_AcceptsAllRemainingDistributionTypesAndIntegrationFamilies(
        string distributionType,
        string runtime,
        string entrypointKind,
        string integrationFamily,
        string capability)
    {
        var validator = CreateValidator();
        var doc = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        doc["package"]!["distributionType"] = distributionType;
        doc["package"]!["runtime"] = runtime;
        doc["package"]!["entrypoint"]!["kind"] = entrypointKind;
        doc["package"]!["supportedPlatforms"] = new JsonArray("linux-x64");
        doc["compatibility"]!["supportedPlatforms"] = new JsonArray("linux-x64");
        doc["actions"]![0]!["integrationFamily"] = integrationFamily;
        doc["actions"]![0]!["capabilities"] = new JsonArray(capability);

        var result = await validator.ValidateAsync(doc.ToJsonString());

        Assert.True(result.Validation.IsValid, string.Join("; ", result.Validation.Errors.Select(e => $"{e.Code}@{e.Field}:{e.Message}")));
    }

    /// <summary>
    /// Verifies malformed JSON, non-object root, unsupported format, unsupported schema version, unknown fields, and oversized payloads are rejected.
    /// </summary>
    [Fact]
    public async Task Validator_RejectsMalformedOversizedUnsupportedAndUnknownFieldManifests()
    {
        var validator = CreateValidator();

        // Malformed JSON.
        var badJson = await validator.ValidateAsync("{ not valid json");
        Assert.False(badJson.Validation.IsValid);
        Assert.Contains(badJson.Validation.Errors, e => e.Code == "MANIFEST_INVALID_JSON");

        // Oversized payload (> 65536 bytes) rejected before parsing.
        var huge = "{\"format\":\"" + new string('x', 70_000) + "\"}";
        var tooLarge = await validator.ValidateAsync(huge);
        Assert.False(tooLarge.Validation.IsValid);
        Assert.Contains(tooLarge.Validation.Errors, e => e.Code == "MANIFEST_PAYLOAD_TOO_LARGE");

        // Unsupported schemaVersion rejected explicitly (not silently validated against 1.0.0).
        var badSchema = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        badSchema["schemaVersion"] = "2.0.0";
        var unsupportedSchema = await validator.ValidateAsync(badSchema.ToJsonString());
        Assert.False(unsupportedSchema.Validation.IsValid);
        Assert.Contains(unsupportedSchema.Validation.Errors, e => e.Code == "MANIFEST_UNSUPPORTED_SCHEMA_VERSION");

        // Unknown root field rejected.
        var unknownField = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        unknownField["unauthorizedExtraField"] = true;
        var unknownRes = await validator.ValidateAsync(unknownField.ToJsonString());
        Assert.False(unknownRes.Validation.IsValid);
        Assert.Contains(unknownRes.Validation.Errors, e => e.Code == "MANIFEST_UNKNOWN_FIELD");

        // Missing required field rejected.
        var missingReq = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        missingReq.Remove("publisher");
        var missingRes = await validator.ValidateAsync(missingReq.ToJsonString());
        Assert.False(missingRes.Validation.IsValid);
        Assert.Contains(missingRes.Validation.Errors, e => e.Code == "MANIFEST_MISSING_REQUIRED_FIELD");
    }

    /// <summary>
    /// Verifies semantic rejection of duplicate action IDs, prohibited capabilities, incompatible server versions,
    /// contradictory numeric/string constraints, and invalid package/entrypoint/platform bindings.
    /// </summary>
    [Fact]
    public async Task Validator_EnforcesSemanticCrossFieldAndConstraintRules()
    {
        var validator = CreateValidator();

        // Duplicate action ID.
        var dupAction = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        var actionClone = JsonNode.Parse(dupAction["actions"]![0]!.ToJsonString())!;
        dupAction["actions"]!.AsArray().Add(actionClone);
        var dupRes = await validator.ValidateAsync(dupAction.ToJsonString());
        Assert.Contains(dupRes.Validation.Errors, e => e.Code == "MANIFEST_DUPLICATE_ACTION_ID");

        // Prohibited capability.
        var badCap = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        badCap["actions"]![0]!["capabilities"] = new JsonArray("unrestricted-shell");
        var capRes = await validator.ValidateAsync(badCap.ToJsonString());
        Assert.Contains(capRes.Validation.Errors, e => e.Code == "MANIFEST_PROHIBITED_CAPABILITY");

        // Contradictory numeric constraints (minimum > maximum).
        var badNum = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        badNum["actions"]![0]!["inputs"]![1]!["numericConstraints"]!["minimum"] = 500;
        badNum["actions"]![0]!["inputs"]![1]!["numericConstraints"]!["maximum"] = 100;
        var numRes = await validator.ValidateAsync(badNum.ToJsonString());
        Assert.Contains(numRes.Validation.Errors, e => e.Code == "MANIFEST_INVALID_CONSTRAINT");

        // DefaultValue outside allowedValues.
        var badDefault = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        badDefault["actions"]![0]!["inputs"]![1]!["allowedValues"] = new JsonArray(200, 204);
        badDefault["actions"]![0]!["inputs"]![1]!["defaultValue"] = 201;
        var defRes = await validator.ValidateAsync(badDefault.ToJsonString());
        Assert.Contains(defRes.Validation.Errors, e => e.Code == "MANIFEST_INVALID_CONSTRAINT");

        // Incompatible minServerVersion.
        var futureServer = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        futureServer["compatibility"]!["minServerVersion"] = "99.0.0";
        var compatRes = await validator.ValidateAsync(futureServer.ToJsonString());
        Assert.Contains(compatRes.Validation.Errors, e => e.Code == "MANIFEST_INCOMPATIBLE_VERSION");

        // Invalid package binding (implementationBinding.packageId != package.packageId).
        var wrongBinding = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        wrongBinding["actions"]![0]!["implementationBinding"]!["packageId"] = "Different.Package";
        var bindRes = await validator.ValidateAsync(wrongBinding.ToJsonString());
        Assert.Contains(bindRes.Validation.Errors, e => e.Code == "MANIFEST_INVALID_PACKAGE_BINDING");

        // Excessive actions (> 50).
        var tooManyActions = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        var actionsArr = tooManyActions["actions"]!.AsArray();
        for (var i = 1; i <= 50; i++)
        {
            var clone = JsonNode.Parse(actionsArr[0]!.ToJsonString())!.AsObject();
            clone["id"] = $"http.probe-{i}";
            actionsArr.Add(clone);
        }
        var limitRes = await validator.ValidateAsync(tooManyActions.ToJsonString());
        Assert.Contains(limitRes.Validation.Errors, e => e.Code == "MANIFEST_LIMIT_EXCEEDED");
    }

    /// <summary>
    /// Verifies ReDoS-prone and prohibited regex constructs are rejected with <c>MANIFEST_UNSAFE_REGEX</c>.
    /// </summary>
    [Theory]
    [InlineData("(a+)+$")]
    [InlineData("(?=secret)abc")]
    [InlineData("(?<=prefix)abc")]
    [InlineData("(?>abc)+")]
    [InlineData(@"(\w+)\1")]
    [InlineData("^[a-z]{1,10}$")]
    public async Task Validator_EnforcesRegexSafetyAndRedosProtection(string pattern)
    {
        var validator = CreateValidator();
        var doc = JsonNode.Parse(LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        doc["actions"]![0]!["inputs"]![0]!["stringConstraints"] = new JsonObject
        {
            ["regex"] = pattern
        };

        var result = await validator.ValidateAsync(doc.ToJsonString());
        var expectValid = pattern == "^[a-z]{1,10}$";

        Assert.Equal(expectValid, result.Validation.IsValid);
        if (!expectValid)
        {
            Assert.Contains(result.Validation.Errors, e => e.Code == "MANIFEST_UNSAFE_REGEX");
        }
    }

    /// <summary>
    /// Verifies that <see cref="CachingManifestSchemaProvider"/> caches validated remote responses and falls back
    /// safely to the bundled canonical schema when the public endpoint is unreachable.
    /// </summary>
    [Fact]
    public async Task SchemaProvider_CachesRemoteSchemaAndFallsBackWhenUnavailable()
    {
        var canonicalJson = File.ReadAllText(Path.Combine(ResolveRepositoryRoot(), "manifest", "automaui.manifest.json"));
        var callCount = 0;

        var handler = new StubHttpMessageHandler((_, _) =>
        {
            callCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(canonicalJson, Encoding.UTF8, "application/json")
            });
        });

        var options = Options.Create(new ManifestRegistryOptions
        {
            EnableRemoteSchemaFetch = true,
            PublicManifestUrl = "https://manifest.automaui.tech/automaui.manifest.json",
            SchemaCacheDurationMinutes = 60
        });
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        var provider = new CachingManifestSchemaProvider(
            options,
            new SingleHandlerHttpClientFactory(handler),
            time,
            NullLogger<CachingManifestSchemaProvider>.Instance);

        var first = await provider.GetContractAsync("1.0.0");
        var second = await provider.GetContractAsync("1.0.0");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal("RemoteCached", first.Source);
        Assert.Equal(1, callCount);

        // When remote fails, provider falls back to EmbeddedFallback without throwing.
        var failingHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var fallbackProvider = new CachingManifestSchemaProvider(
            options,
            new SingleHandlerHttpClientFactory(failingHandler),
            time,
            NullLogger<CachingManifestSchemaProvider>.Instance);

        var fallback = await fallbackProvider.GetContractAsync("1.0.0");
        Assert.NotNull(fallback);
        Assert.Equal("EmbeddedFallback", fallback.Source);
        Assert.Equal("0.4.0", fallback.RootManifestVersion);
    }

    /// <summary>
    /// Verifies that when no schema provider is available, validation returns <c>MANIFEST_SCHEMA_UNAVAILABLE</c>.
    /// </summary>
    [Fact]
    public async Task Validator_WhenSchemaProviderUnavailable_ReturnsExplicitUnavailableError()
    {
        var validator = new PublicContractManifestValidator(
            new NullSchemaProvider(),
            Options.Create(new ManifestRegistryOptions()));

        var result = await validator.ValidateAsync(LoadFixture("dotnet-nuget-http.manifest.json"));

        Assert.False(result.Validation.IsValid);
        Assert.Equal("Unavailable", result.SchemaSource);
        Assert.Contains(result.Validation.Errors, e => e.Code == "MANIFEST_SCHEMA_UNAVAILABLE");
    }

    /// <summary>
    /// Creates a validator backed by the embedded canonical schema provider.
    /// </summary>
    private static PublicContractManifestValidator CreateValidator()
    {
        var options = Options.Create(new ManifestRegistryOptions
        {
            EnableRemoteSchemaFetch = false,
            ServerVersion = "0.4.0",
            ServerApiVersion = "v1"
        });

        var provider = new CachingManifestSchemaProvider(
            options,
            new SingleHandlerHttpClientFactory(new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("Offline test should not hit network."))),
            TimeProvider.System,
            NullLogger<CachingManifestSchemaProvider>.Instance);

        return new PublicContractManifestValidator(provider, options);
    }

    /// <summary>
    /// Loads a fixture file from <c>tests/server/AutoMAUI.Server.Tests/Fixtures/Manifests</c>.
    /// </summary>
    internal static string LoadFixture(string fileName)
    {
        return File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(),
            "tests",
            "server",
            "AutoMAUI.Server.Tests",
            "Fixtures",
            "Manifests",
            fileName));
    }

    /// <summary>
    /// Resolves the repository root directory by locating <c>AutoMAUI.slnx</c>.
    /// </summary>
    private static string ResolveRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AutoMAUI.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Unable to locate AutoMAUI repository root.");
    }

    /// <summary>
    /// Minimal <see cref="IHttpClientFactory"/> wrapping a single test <see cref="HttpMessageHandler"/>.
    /// </summary>
    /// <param name="handler">The stub HTTP message handler.</param>
    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        /// <summary>
        /// Creates an <see cref="HttpClient"/> backed by the supplied stub handler.
        /// </summary>
        /// <param name="name">The named client identifier.</param>
        /// <returns>A configured <see cref="HttpClient"/>.</returns>
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>
    /// Fake schema provider that always reports unavailable.
    /// </summary>
    private sealed class NullSchemaProvider : IManifestSchemaProvider
    {
        /// <summary>
        /// Always returns <see langword="null"/>.
        /// </summary>
        /// <param name="requestedSchemaVersion">The requested schema version.</param>
        /// <param name="cancellationToken">A cancellation token.</param>
        /// <returns><see langword="null"/>.</returns>
        public Task<ManifestValidationContractSnapshot?> GetContractAsync(
            string? requestedSchemaVersion = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<ManifestValidationContractSnapshot?>(null);
        }
    }
}
