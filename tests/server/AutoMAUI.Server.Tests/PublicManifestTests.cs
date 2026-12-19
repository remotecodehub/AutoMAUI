using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Validates the canonical public AutoMAUI manifest (<c>manifest/automaui.manifest.json</c>),
/// built-in action catalog parity, custom action JSON Schema contract, representative fixtures,
/// MAUI identity alignment, and GitHub Pages publication workflow offline.
/// </summary>
[Trait("Category", "PublicManifest")]
public sealed class PublicManifestTests
{
    /// <summary>
    /// Strict Semantic Versioning 2.0.0 regular expression with bounded timeout.
    /// </summary>
    private static readonly Regex SemVerRegex = new(
        @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// Verifies JSON syntax, required root metadata, canonical URL, SemVer versions, and trust model boundaries.
    /// </summary>
    [Fact]
    public void CanonicalManifest_HasValidJsonRequiredRootMetadataAndTrustModel()
    {
        using var document = LoadManifestDocument();
        var root = document.RootElement;

        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.Equal("automaui.root.manifest", GetRequiredString(root, "format"));
        AssertValidSemVer(GetRequiredString(root, "schemaVersion"));
        AssertValidSemVer(GetRequiredString(root, "manifestVersion"));
        Assert.Equal("0.4.0", GetRequiredString(root, "manifestVersion"));
        Assert.Equal("https://manifest.automaui.tech/automaui.manifest.json", GetRequiredString(root, "canonicalUrl"));
        Assert.Contains("{manifestVersion}", GetRequiredString(root, "versionedUrlTemplate"), StringComparison.Ordinal);

        var publication = GetRequiredObject(root, "publication");
        Assert.Equal("RemoteCodeHub", GetRequiredString(publication, "publisher"));
        Assert.Equal("remotecodehub", GetRequiredString(publication, "repositoryOwner"));
        Assert.Equal("manifest/automaui.manifest.json", GetRequiredString(publication, "sourcePath"));
        Assert.Equal("gh-pages", GetRequiredString(publication, "publicationBranch"));
        Assert.Equal("manifest.automaui.tech", GetRequiredString(publication, "customDomain"));
        Assert.True(DateTimeOffset.TryParse(GetRequiredString(publication, "publishedAtUtc"), out _));

        var sourceFile = Path.Combine(ResolveRepositoryRoot(), GetRequiredString(publication, "sourcePath"));
        Assert.True(File.Exists(sourceFile), $"Expected canonical manifest at {sourceFile}.");

        var versioningPolicy = GetRequiredObject(root, "versioningPolicy");
        Assert.Equal("semver-2.0.0", GetRequiredString(versioningPolicy, "scheme"));
        Assert.True(versioningPolicy.GetProperty("latestUrlStable").GetBoolean());
        Assert.True(versioningPolicy.GetProperty("immutableVersionedArtifacts").GetBoolean());

        var trustModel = GetRequiredObject(root, "trustModel");
        Assert.True(trustModel.GetProperty("manifestIsDeclarativeOnly").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(GetRequiredString(trustModel, "registeredManifest")));
        Assert.False(string.IsNullOrWhiteSpace(GetRequiredString(trustModel, "installedPackage")));
        Assert.False(string.IsNullOrWhiteSpace(GetRequiredString(trustModel, "authorizedImplementation")));

        var prohibited = GetStringArray(trustModel, "prohibitedCapabilities");
        Assert.Contains("arbitrary-code-execution", prohibited);
        Assert.Contains("unrestricted-shell", prohibited);
        Assert.Contains("unrestricted-filesystem", prohibited);
        Assert.Contains("unrestricted-network", prohibited);
        Assert.Contains("direct-database-access", prohibited);
    }

    /// <summary>
    /// Verifies built-in <c>server-api</c>, <c>maui-client</c>, <c>client-shared-ui</c>, and <c>web-client</c> definitions,
    /// MAUI identity alignment, lifecycle separation, and internal component references.
    /// </summary>
    [Fact]
    public void BuiltInComponents_SeparateServerNativeMauiSharedUiAndWebClientWithAccurateIdentity()
    {
        using var document = LoadManifestDocument();
        var root = document.RootElement;
        var canonicalUrl = GetRequiredString(root, "canonicalUrl");
        var builtInPackage = GetRequiredObject(root, "builtInPackage");

        Assert.Equal("automaui.core", GetRequiredString(builtInPackage, "packageId"));
        Assert.Equal("built-in", GetRequiredString(builtInPackage, "packageKind"));
        Assert.Equal("RemoteCodeHub", GetRequiredString(builtInPackage, "publisher"));
        AssertValidSemVer(GetRequiredString(builtInPackage, "version"));
        Assert.True(builtInPackage.GetProperty("distinguishesFromCustomPackages").GetBoolean());

        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var component in builtInPackage.GetProperty("components").EnumerateArray())
        {
            var id = GetRequiredString(component, "id");
            Assert.True(byId.TryAdd(id, component), $"Duplicate built-in component id '{id}'.");
            AssertValidSemVer(GetRequiredString(component, "version"));
            Assert.False(string.IsNullOrWhiteSpace(GetRequiredString(component, "purpose")));
            Assert.NotEmpty(GetStringArray(component, "responsibilities"));
            Assert.NotEmpty(GetStringArray(component, "supportedPlatforms"));
            Assert.NotEmpty(GetStringArray(component, "capabilities"));
            Assert.True(component.GetProperty("dependencies").GetArrayLength() > 0);
        }

        Assert.True(byId.ContainsKey("server-api"));
        Assert.True(byId.ContainsKey("maui-client"));
        Assert.True(byId.ContainsKey("client-shared-ui"));
        Assert.True(byId.ContainsKey("web-client"));

        var serverDist = GetRequiredObject(byId["server-api"], "distribution");
        var mauiDist = GetRequiredObject(byId["maui-client"], "distribution");
        var webDist = GetRequiredObject(byId["web-client"], "distribution");

        Assert.Equal("server-deployment", GetRequiredString(serverDist, "lifecycleBoundary"));
        Assert.Equal("client-installation", GetRequiredString(mauiDist, "lifecycleBoundary"));
        Assert.Equal("web-deployment", GetRequiredString(webDist, "lifecycleBoundary"));

        Assert.Equal("tech.remotecodehub.automaui", GetRequiredString(mauiDist, "applicationId"));
        Assert.Equal("RemoteCodeHub", GetRequiredString(mauiDist, "company"));
        Assert.Equal("AutoMAUI.Client", GetRequiredString(mauiDist, "product"));
        Assert.Equal("RemoteCodeHub/AutoMAUI.Client", GetRequiredString(mauiDist, "desktopAppDataRelativePath"));
        Assert.True(mauiDist.GetProperty("supportsLocalFileSystem").GetBoolean());

        Assert.False(webDist.TryGetProperty("applicationId", out _), "Web host must not declare a native MAUI ApplicationId.");
        Assert.False(webDist.GetProperty("supportsLocalFileSystem").GetBoolean());

        var mauiCompat = GetRequiredObject(byId["maui-client"], "compatibility");
        Assert.Equal("server-api", GetRequiredString(mauiCompat, "communicatesWithComponentId"));
        Assert.Equal("client-shared-ui", GetRequiredString(mauiCompat, "sharedUiComponentId"));
        Assert.Equal(canonicalUrl, GetRequiredString(mauiCompat, "manifestDiscoveryUrl"));

        var webCompat = GetRequiredObject(byId["web-client"], "compatibility");
        Assert.Equal("server-api", GetRequiredString(webCompat, "communicatesWithComponentId"));
        Assert.Equal("client-shared-ui", GetRequiredString(webCompat, "sharedUiComponentId"));
        Assert.Equal(canonicalUrl, GetRequiredString(webCompat, "manifestDiscoveryUrl"));

        var serverSchemas = GetStringArray(GetRequiredObject(byId["server-api"], "compatibility"), "supportedCustomManifestSchemaVersions");
        var validationSchemas = GetStringArray(GetRequiredObject(root, "manifestValidation"), "supportedSchemaVersions");
        Assert.Equal(validationSchemas, serverSchemas);
    }

    /// <summary>
    /// Cross-checks every built-in action in <c>manifest/automaui.manifest.json</c> against the actual
    /// <see cref="DefaultActivityCatalog"/> implementation, including execution statuses, parameter contracts, and transform operations.
    /// </summary>
    [Fact]
    public void BuiltInActions_MatchActualDefaultActivityCatalogAndTransformOperations()
    {
        using var document = LoadManifestDocument();
        var serverComponent = document.RootElement
            .GetProperty("builtInPackage")
            .GetProperty("components")
            .EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == "server-api");

        var manifestActions = serverComponent.GetProperty("builtInActions")
            .EnumerateArray()
            .ToDictionary(a => GetRequiredString(a, "id"), StringComparer.OrdinalIgnoreCase);

        var catalogEntries = new DefaultActivityCatalog().GetAll();
        var catalogById = catalogEntries.ToDictionary(e => e.ActivityType, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in catalogEntries)
        {
            Assert.True(manifestActions.TryGetValue(entry.ActivityType, out var action),
                $"Built-in catalog activity '{entry.ActivityType}' is missing from manifest.");

            Assert.Equal(entry.DisplayName, GetRequiredString(action, "displayName"));

            var expectedExecutable = entry.SupportStatus == ActivitySupportStatus.Executable;
            Assert.Equal(expectedExecutable, action.GetProperty("executable").GetBoolean());
            Assert.Equal(entry.SupportStatus.ToString(), GetRequiredString(action, "executionStatus"));

            var manifestInputs = action.GetProperty("inputs").EnumerateArray().ToList();
            var manifestInputNames = manifestInputs.Select(i => GetRequiredString(i, "name")).ToHashSet(StringComparer.Ordinal);
            var manifestRequiredNames = manifestInputs
                .Where(i => i.GetProperty("required").GetBoolean())
                .Select(i => GetRequiredString(i, "name"))
                .ToHashSet(StringComparer.Ordinal);

            Assert.Equal(entry.AllowedParameters.ToHashSet(StringComparer.Ordinal), manifestInputNames);
            Assert.Equal(entry.RequiredParameters.ToHashSet(StringComparer.Ordinal), manifestRequiredNames);
        }

        // Any manifest-declared built-in actions not yet in DefaultActivityCatalog (such as mcp.http and mcp.stdio)
        // must never be advertised as executable.
        foreach (var (actionId, action) in manifestActions)
        {
            if (!catalogById.ContainsKey(actionId))
            {
                Assert.False(action.GetProperty("executable").GetBoolean(),
                    $"Action '{actionId}' is not in DefaultActivityCatalog and must not be advertised as executable.");
                Assert.Equal("NotImplemented", GetRequiredString(action, "executionStatus"));
            }
        }

        var subflow = manifestActions["workflow.subflow"];
        Assert.False(subflow.GetProperty("executable").GetBoolean());
        Assert.Equal("NotImplemented", GetRequiredString(subflow, "executionStatus"));

        var transform = manifestActions["data.transform"];
        var opInput = transform.GetProperty("inputs").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "operation");
        var allowedOps = GetStringArray(opInput, "allowedValues");
        string[] expectedOps = ["concat", "format", "uppercase", "lowercase", "trim", "add", "subtract", "multiply", "divide", "json.select"];
        Assert.Equal(expectedOps, allowedOps);

        var opContracts = GetRequiredObject(transform, "operationContracts");
        foreach (var op in expectedOps)
        {
            Assert.True(opContracts.TryGetProperty(op, out _), $"Missing operationContract for data.transform '{op}'.");
        }
    }

    /// <summary>
    /// Verifies both built-in MCP transport declarations (<c>mcp.http</c> and <c>mcp.stdio</c>) are accurately represented,
    /// distinguish HTTP vs STDIO requirements, support tool discovery, and are not advertised as executable.
    /// </summary>
    [Fact]
    public void BuiltInMcpActions_RepresentHttpAndStdioTransportsSafelyAndNotExecutable()
    {
        using var document = LoadManifestDocument();
        var serverComponent = document.RootElement
            .GetProperty("builtInPackage")
            .GetProperty("components")
            .EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == "server-api");

        var actions = serverComponent.GetProperty("builtInActions")
            .EnumerateArray()
            .ToDictionary(a => GetRequiredString(a, "id"), StringComparer.Ordinal);

        Assert.True(actions.TryGetValue("mcp.http", out var mcpHttp));
        Assert.True(actions.TryGetValue("mcp.stdio", out var mcpStdio));

        Assert.Equal("http", GetRequiredString(mcpHttp, "transport"));
        Assert.Equal("mcp", GetRequiredString(mcpHttp, "integrationFamily"));
        Assert.False(mcpHttp.GetProperty("executable").GetBoolean());
        Assert.Equal("NotImplemented", GetRequiredString(mcpHttp, "executionStatus"));
        Assert.True(GetRequiredObject(mcpHttp, "hostRequirements").GetProperty("requiresEndpointAuthorization").GetBoolean());
        Assert.False(GetRequiredObject(mcpHttp, "packageRelationship").GetProperty("requiresInstalledExecutable").GetBoolean());
        Assert.True(GetRequiredObject(mcpHttp, "toolDiscovery").GetProperty("supportsDynamicToolDiscovery").GetBoolean());

        Assert.Equal("stdio", GetRequiredString(mcpStdio, "transport"));
        Assert.Equal("mcp", GetRequiredString(mcpStdio, "integrationFamily"));
        Assert.False(mcpStdio.GetProperty("executable").GetBoolean());
        Assert.Equal("NotImplemented", GetRequiredString(mcpStdio, "executionStatus"));
        Assert.True(GetRequiredObject(mcpStdio, "hostRequirements").GetProperty("requiresInstalledApprovedExecutable").GetBoolean());
        Assert.True(GetRequiredObject(mcpStdio, "packageRelationship").GetProperty("requiresInstalledExecutable").GetBoolean());
        Assert.Contains("dotnet-tool", GetStringArray(GetRequiredObject(mcpStdio, "packageRelationship"), "supportedDistributionTypes"));
        Assert.Contains("dnx-tool", GetStringArray(GetRequiredObject(mcpStdio, "packageRelationship"), "supportedDistributionTypes"));
        Assert.Contains("browser-wasm", GetStringArray(GetRequiredObject(mcpStdio, "hostRequirements"), "unsupportedPlatforms"));
        Assert.Contains("android", GetStringArray(GetRequiredObject(mcpStdio, "hostRequirements"), "unsupportedPlatforms"));
        Assert.True(GetRequiredObject(mcpStdio, "toolDiscovery").GetProperty("supportsDynamicToolDiscovery").GetBoolean());
    }

    /// <summary>
    /// Verifies integration families (including Appium and MCP), separation from distribution/runtime/platform taxonomies,
    /// <c>dotnet-tool</c> / <c>dnx-tool</c> models, and the embedded Draft 2020-12 JSON Schema in <c>manifestValidation</c>.
    /// </summary>
    [Fact]
    public void ManifestValidation_DefinesAppiumTaxonomiesAndFormalJsonSchema202012()
    {
        using var document = LoadManifestDocument();
        var validation = GetRequiredObject(document.RootElement, "manifestValidation");

        Assert.Equal("automaui.custom-action.manifest", GetRequiredString(validation, "acceptedCustomManifestFormat"));
        Assert.True(validation.GetProperty("languageNeutral").GetBoolean());
        Assert.Equal("reject", GetRequiredString(validation, "unknownFieldsPolicy"));

        var families = validation.GetProperty("integrationFamilies")
            .EnumerateArray()
            .ToDictionary(f => GetRequiredString(f, "id"), StringComparer.Ordinal);

        string[] expectedFamilies = ["selenium", "appium", "appium-windows-desktop", "appium-macos-desktop", "robot-framework", "http-rest", "mcp", "cli-powershell", "cli-bash", "cli-generic"];
        foreach (var familyId in expectedFamilies)
        {
            Assert.True(families.ContainsKey(familyId), $"Missing integration family '{familyId}'.");
        }

        var appium = families["appium"];
        Assert.Equal("Appium", GetRequiredString(appium, "framework"));
        Assert.False(appium.GetProperty("implementedInServer").GetBoolean());
        Assert.True(appium.GetProperty("requiresInstalledImplementation").GetBoolean());
        Assert.True(appium.GetProperty("requiresAuthorizedAdapter").GetBoolean());
        Assert.Contains("mobile", GetRequiredString(appium, "description"), StringComparison.OrdinalIgnoreCase);

        var winDesktop = families["appium-windows-desktop"];
        Assert.Equal("Appium", GetRequiredString(winDesktop, "framework"));
        Assert.Equal("appium-wincore-driver", GetRequiredString(winDesktop, "driver"));
        Assert.Equal("Windows UI Automation", GetRequiredString(winDesktop, "automationBackend"));
        Assert.False(winDesktop.GetProperty("implementedInServer").GetBoolean());
        Assert.Equal(["windows-x64"], GetStringArray(winDesktop, "allowedHostPlatforms"));
        var winTechs = GetStringArray(winDesktop, "supportedApplicationTechnologies");
        Assert.Contains("WinUI 3", winTechs);
        Assert.Contains("WPF", winTechs);
        Assert.Contains("WinForms", winTechs);
        Assert.Contains("UWP", winTechs);
        Assert.Contains("Win32", winTechs);

        var macDesktop = families["appium-macos-desktop"];
        Assert.Equal("Appium", GetRequiredString(macDesktop, "framework"));
        Assert.Equal("appium-mac2-driver", GetRequiredString(macDesktop, "driver"));
        Assert.Equal("Apple XCTest / WebDriverAgentMac", GetRequiredString(macDesktop, "automationBackend"));
        Assert.False(macDesktop.GetProperty("implementedInServer").GetBoolean());
        Assert.Equal(["macos-arm64"], GetStringArray(macDesktop, "allowedHostPlatforms"));
        Assert.Contains("macos-accessibility-xcode-helper", GetStringArray(macDesktop, "requiredPermissions"));

        var mcp = families["mcp"];
        Assert.False(mcp.GetProperty("implementedInServer").GetBoolean());
        Assert.Equal(["http", "stdio"], GetStringArray(mcp, "supportedTransports"));

        var distTypes = GetStringArray(validation, "packageDistributionTypes");
        var runtimes = GetStringArray(validation, "implementationRuntimes");
        var targets = GetStringArray(validation, "executionTargets");
        var platforms = GetStringArray(validation, "hostPlatforms");

        Assert.Empty(families.Keys.Intersect(distTypes, StringComparer.Ordinal));
        Assert.Empty(families.Keys.Intersect(runtimes, StringComparer.Ordinal));
        Assert.Contains("dotnet-nuget", distTypes);
        Assert.Contains("dotnet-tool", distTypes);
        Assert.Contains("dnx-tool", distTypes);
        Assert.Contains("cli-tool", distTypes);
        Assert.Contains("python-package", distTypes);
        Assert.Contains("container-tool", distTypes);
        Assert.Contains("external-adapter", distTypes);
        Assert.Equal(["server-hosted", "client-hosted", "externally-hosted"], targets);
        Assert.Contains("browser-wasm", platforms);

        var distModels = GetRequiredObject(validation, "packageDistributionModels");
        Assert.True(distModels.TryGetProperty("dotnet-nuget", out _));
        Assert.True(distModels.TryGetProperty("dotnet-tool", out var dotnetToolModel));
        Assert.True(distModels.TryGetProperty("dnx-tool", out var dnxToolModel));
        Assert.True(distModels.TryGetProperty("cli-tool", out _));
        Assert.Contains("android", GetStringArray(dotnetToolModel, "disallowedPlatforms"));
        Assert.Contains("browser-wasm", GetStringArray(dotnetToolModel, "disallowedPlatforms"));
        Assert.Contains("android", GetStringArray(dnxToolModel, "disallowedPlatforms"));
        Assert.Contains("browser-wasm", GetStringArray(dnxToolModel, "disallowedPlatforms"));

        var schema = GetRequiredObject(validation, "customActionManifestSchema");
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", GetRequiredString(schema, "$schema"));
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());

        var defs = GetRequiredObject(schema, "$defs");
        foreach (var def in defs.EnumerateObject())
        {
            Assert.False(def.Value.GetProperty("additionalProperties").GetBoolean(),
                $"Schema $defs.{def.Name} must set additionalProperties: false.");
        }

        var lifecycle = GetRequiredObject(validation, "manifestPackageLifecycle");
        Assert.True(lifecycle.GetProperty("registrationDoesNotImplyInstallation").GetBoolean());
        Assert.True(lifecycle.GetProperty("registrationDoesNotImplyArtifactTrust").GetBoolean());
        Assert.Equal(8, lifecycle.GetProperty("steps").GetArrayLength());
    }

    /// <summary>
    /// Validates all three representative custom package manifest fixtures (.NET/NuGet, CLI tool, Appium) against the
    /// public <c>manifestValidation</c> contract without downloading or executing any external packages.
    /// </summary>
    /// <param name="fixtureName">The fixture file name under <c>Fixtures/Manifests</c>.</param>
    [Theory]
    [InlineData("dotnet-nuget-http.manifest.json")]
    [InlineData("cli-powershell-tool.manifest.json")]
    [InlineData("appium-mobile.manifest.json")]
    [InlineData("appium-windows-desktop.manifest.json")]
    [InlineData("appium-macos-desktop.manifest.json")]
    [InlineData("dotnet-tool-mcp-stdio.manifest.json")]
    [InlineData("dnx-tool-mcp-stdio.manifest.json")]
    public void CustomManifestFixtures_ConformToManifestValidationContract(string fixtureName)
    {
        using var rootDoc = LoadManifestDocument();
        var fixturePath = Path.Combine(ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", fixtureName);
        Assert.True(File.Exists(fixturePath), $"Missing fixture {fixturePath}.");

        var rawJson = File.ReadAllText(fixturePath);
        var errors = ValidateCustomManifestAgainstContract(rawJson, rootDoc.RootElement.GetProperty("manifestValidation"));
        Assert.Empty(errors);
    }

    /// <summary>
    /// Verifies the custom manifest contract rejects missing required fields, unknown fields, invalid IDs/versions,
    /// incompatible platforms/runtimes, mismatched package bindings, prohibited capabilities, unsafe regexes, and limit violations.
    /// </summary>
    [Fact]
    public void CustomManifestContract_RejectsInvalidUnknownIncompatibleProhibitedAndUnsafeRegexManifests()
    {
        using var rootDoc = LoadManifestDocument();
        var contract = rootDoc.RootElement.GetProperty("manifestValidation");
        var baseFixture = File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", "dotnet-nuget-http.manifest.json"));

        // 1. Missing required field
        var missingField = JsonNode.Parse(baseFixture)!.AsObject();
        missingField.Remove("publisher");
        Assert.Contains("MANIFEST_MISSING_REQUIRED_FIELD", ValidateCustomManifestAgainstContract(missingField.ToJsonString(), contract));

        // 2. Unknown field (additionalProperties: false)
        var unknownField = JsonNode.Parse(baseFixture)!.AsObject();
        unknownField["unexpectedExtra"] = "nope";
        Assert.Contains("MANIFEST_UNKNOWN_FIELD", ValidateCustomManifestAgainstContract(unknownField.ToJsonString(), contract));

        // 3. Invalid identifier & version
        var badIdVersion = JsonNode.Parse(baseFixture)!.AsObject();
        badIdVersion["manifestId"] = "INVALID ID";
        badIdVersion["version"] = "not-semver";
        var idVerErrors = ValidateCustomManifestAgainstContract(badIdVersion.ToJsonString(), contract);
        Assert.Contains("MANIFEST_INVALID_IDENTIFIER", idVerErrors);
        Assert.Contains("MANIFEST_INVALID_VERSION", idVerErrors);

        // 4. Incompatible runtime and platform
        var badRuntime = JsonNode.Parse(baseFixture)!.AsObject();
        badRuntime["package"]!["runtime"] = "unsupported-runtime";
        badRuntime["package"]!["supportedPlatforms"] = new JsonArray("unsupported-os");
        Assert.Contains("MANIFEST_INCOMPATIBLE_VERSION", ValidateCustomManifestAgainstContract(badRuntime.ToJsonString(), contract));

        // 5. Mismatched action implementationBinding.packageId vs package.packageId
        var badBinding = JsonNode.Parse(baseFixture)!.AsObject();
        badBinding["actions"]![0]!["implementationBinding"]!["packageId"] = "Different.Package";
        Assert.Contains("MANIFEST_INVALID_PACKAGE_BINDING", ValidateCustomManifestAgainstContract(badBinding.ToJsonString(), contract));

        // 6. Prohibited capability
        var badCapability = JsonNode.Parse(baseFixture)!.AsObject();
        badCapability["actions"]![0]!["capabilities"] = new JsonArray("arbitrary-code-execution");
        Assert.Contains("MANIFEST_PROHIBITED_CAPABILITY", ValidateCustomManifestAgainstContract(badCapability.ToJsonString(), contract));

        // 7. Unsafe regex (ReDoS nested quantifier and over-length)
        var badRegex = JsonNode.Parse(baseFixture)!.AsObject();
        badRegex["actions"]![0]!["inputs"]![0]!["stringConstraints"]!["regex"] = "(a+)+$";
        Assert.Contains("MANIFEST_UNSAFE_REGEX", ValidateCustomManifestAgainstContract(badRegex.ToJsonString(), contract));

        var longRegex = JsonNode.Parse(baseFixture)!.AsObject();
        longRegex["actions"]![0]!["inputs"]![0]!["stringConstraints"]!["regex"] = new string('a', 300);
        Assert.Contains("MANIFEST_UNSAFE_REGEX", ValidateCustomManifestAgainstContract(longRegex.ToJsonString(), contract));

        // 8. Payload size limit exceeded
        var oversized = JsonNode.Parse(baseFixture)!.AsObject();
        oversized["description"] = new string('x', 70_000);
        Assert.Contains("MANIFEST_PAYLOAD_TOO_LARGE", ValidateCustomManifestAgainstContract(oversized.ToJsonString(), contract));

        // 9. Invalid distribution/platform/entrypoint combinations for dotnet-tool and dnx-tool
        var dnxFixture = File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", "dnx-tool-mcp-stdio.manifest.json"));

        var dnxOnWasm = JsonNode.Parse(dnxFixture)!.AsObject();
        dnxOnWasm["package"]!["supportedPlatforms"] = new JsonArray("browser-wasm");
        Assert.Contains("MANIFEST_INCOMPATIBLE_VERSION", ValidateCustomManifestAgainstContract(dnxOnWasm.ToJsonString(), contract));

        var dnxWrongEntrypoint = JsonNode.Parse(dnxFixture)!.AsObject();
        dnxWrongEntrypoint["package"]!["entrypoint"]!["kind"] = "dotnet-assembly-type";
        Assert.Contains("MANIFEST_INVALID_PACKAGE_BINDING", ValidateCustomManifestAgainstContract(dnxWrongEntrypoint.ToJsonString(), contract));

        var dotnetToolFixture = File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", "dotnet-tool-mcp-stdio.manifest.json"));
        var dotnetToolPythonRuntime = JsonNode.Parse(dotnetToolFixture)!.AsObject();
        dotnetToolPythonRuntime["package"]!["runtime"] = "python-3.10+";
        Assert.Contains("MANIFEST_INCOMPATIBLE_VERSION", ValidateCustomManifestAgainstContract(dotnetToolPythonRuntime.ToJsonString(), contract));

        // 10. Appium desktop negative cases: incompatible platform, wrong driver, missing permissions/runtime metadata
        var winDesktopFixture = File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", "appium-windows-desktop.manifest.json"));

        var winOnMac = JsonNode.Parse(winDesktopFixture)!.AsObject();
        winOnMac["package"]!["supportedPlatforms"] = new JsonArray("macos-arm64");
        Assert.Contains("MANIFEST_INCOMPATIBLE_VERSION", ValidateCustomManifestAgainstContract(winOnMac.ToJsonString(), contract));

        var winWrongDriver = JsonNode.Parse(winDesktopFixture)!.AsObject();
        winWrongDriver["actions"]![0]!["driverRequirements"]!["driver"] = "winappdriver";
        Assert.Contains("MANIFEST_INVALID_PACKAGE_BINDING", ValidateCustomManifestAgainstContract(winWrongDriver.ToJsonString(), contract));

        var winMissingPermissions = JsonNode.Parse(winDesktopFixture)!.AsObject();
        winMissingPermissions["actions"]![0]!.AsObject().Remove("driverRequirements");
        Assert.Contains("MANIFEST_MISSING_REQUIRED_FIELD", ValidateCustomManifestAgainstContract(winMissingPermissions.ToJsonString(), contract));

        var macDesktopFixture = File.ReadAllText(Path.Combine(
            ResolveRepositoryRoot(), "tests", "server", "AutoMAUI.Server.Tests", "Fixtures", "Manifests", "appium-macos-desktop.manifest.json"));

        var macOnWindows = JsonNode.Parse(macDesktopFixture)!.AsObject();
        macOnWindows["package"]!["supportedPlatforms"] = new JsonArray("windows-x64");
        Assert.Contains("MANIFEST_INCOMPATIBLE_VERSION", ValidateCustomManifestAgainstContract(macOnWindows.ToJsonString(), contract));

        var macWrongDriver = JsonNode.Parse(macDesktopFixture)!.AsObject();
        macWrongDriver["actions"]![0]!["driverRequirements"]!["driver"] = "appium-wincore-driver";
        Assert.Contains("MANIFEST_INVALID_PACKAGE_BINDING", ValidateCustomManifestAgainstContract(macWrongDriver.ToJsonString(), contract));

        var macMissingRuntimeVersion = JsonNode.Parse(macDesktopFixture)!.AsObject();
        macMissingRuntimeVersion["package"]!.AsObject().Remove("requiredRuntimeVersion");
        Assert.Contains("MANIFEST_MISSING_REQUIRED_FIELD", ValidateCustomManifestAgainstContract(macMissingRuntimeVersion.ToJsonString(), contract));
    }

    /// <summary>
    /// Verifies the native MAUI project and Windows manifest use the canonical <c>tech.remotecodehub.automaui</c>
    /// application ID and <c>RemoteCodeHub</c> / <c>AutoMAUI.Client</c> metadata while WebAssembly has no native ApplicationId.
    /// </summary>
    [Fact]
    public void MauiProjectAndPlatformManifest_UseCanonicalIdentityAndPublisherMetadata()
    {
        var repoRoot = ResolveRepositoryRoot();
        var mauiCsproj = File.ReadAllText(Path.Combine(repoRoot, "src", "client", "AutoMAUI.Client", "AutoMAUI.Client.csproj"));
        var webCsproj = File.ReadAllText(Path.Combine(repoRoot, "src", "client", "AutoMAUI.Client.Web", "AutoMAUI.Client.Web.csproj"));
        var appxManifest = File.ReadAllText(Path.Combine(repoRoot, "src", "client", "AutoMAUI.Client", "Platforms", "Windows", "Package.appxmanifest"));

        Assert.Contains("<ApplicationId>tech.remotecodehub.automaui</ApplicationId>", mauiCsproj, StringComparison.Ordinal);
        Assert.Contains("<Company>RemoteCodeHub</Company>", mauiCsproj, StringComparison.Ordinal);
        Assert.Contains("<Product>AutoMAUI.Client</Product>", mauiCsproj, StringComparison.Ordinal);
        Assert.DoesNotContain("com.companyname.automaui.client", mauiCsproj, StringComparison.OrdinalIgnoreCase);

        Assert.DoesNotContain("<ApplicationId>", webCsproj, StringComparison.Ordinal);

        Assert.Contains("Name=\"tech.remotecodehub.automaui\"", appxManifest, StringComparison.Ordinal);
        Assert.Contains("Publisher=\"CN=RemoteCodeHub\"", appxManifest, StringComparison.Ordinal);
        Assert.Contains("<PublisherDisplayName>RemoteCodeHub</PublisherDisplayName>", appxManifest, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the GitHub Pages publication workflow validates before publishing, writes the custom domain <c>CNAME</c>,
    /// preserves immutable versioned manifests, and never publishes on pull requests.
    /// </summary>
    [Fact]
    public void PublicationWorkflow_ValidatesBeforePublishingAndConfiguresCnameAndImmutability()
    {
        var workflowPath = Path.Combine(ResolveRepositoryRoot(), ".github", "workflows", "publish-manifest.yml");
        Assert.True(File.Exists(workflowPath), $"Missing publication workflow at {workflowPath}.");

        var yaml = File.ReadAllText(workflowPath);
        Assert.Contains("validate-manifest:", yaml, StringComparison.Ordinal);
        Assert.Contains("publish-gh-pages:", yaml, StringComparison.Ordinal);
        Assert.Contains("needs: validate-manifest", yaml, StringComparison.Ordinal);
        Assert.Contains("github.event_name != 'pull_request'", yaml, StringComparison.Ordinal);
        Assert.Contains("Category=PublicManifest", yaml, StringComparison.Ordinal);
        Assert.Contains("gh-pages", yaml, StringComparison.Ordinal);
        Assert.Contains("CNAME", yaml, StringComparison.Ordinal);
        Assert.Contains("versions/${VERSION}", yaml, StringComparison.Ordinal);
    }

    /// <summary>
    /// Validates a candidate custom action manifest JSON string against the rules and JSON Schema metadata declared in
    /// <c>manifestValidation</c>, returning machine-readable error codes.
    /// </summary>
    /// <param name="rawJson">The raw UTF-8 JSON manifest document.</param>
    /// <param name="contract">The <c>manifestValidation</c> JSON element from the canonical root manifest.</param>
    /// <returns>The list of machine-readable validation error codes (empty when valid).</returns>
    private static List<string> ValidateCustomManifestAgainstContract(string rawJson, JsonElement contract)
    {
        var errors = new List<string>();
        var limits = contract.GetProperty("limits");
        if (Encoding.UTF8.GetByteCount(rawJson) > limits.GetProperty("maxPayloadBytes").GetInt32())
        {
            errors.Add("MANIFEST_PAYLOAD_TOO_LARGE");
            return errors;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson);
        }
        catch (JsonException)
        {
            errors.Add("MANIFEST_INVALID_JSON");
            return errors;
        }

        using (doc)
        {
            var root = doc.RootElement;
            var schema = contract.GetProperty("customActionManifestSchema");
            var requiredRoot = GetStringArray(schema, "required");
            var allowedRoot = schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

            foreach (var req in requiredRoot)
            {
                if (!root.TryGetProperty(req, out _))
                {
                    errors.Add("MANIFEST_MISSING_REQUIRED_FIELD");
                }
            }

            foreach (var prop in root.EnumerateObject())
            {
                if (!allowedRoot.Contains(prop.Name))
                {
                    errors.Add("MANIFEST_UNKNOWN_FIELD");
                }
            }

            var idRules = contract.GetProperty("identifierRules");
            var manifestIdRegex = new Regex(idRules.GetProperty("manifestIdPattern").GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            var actionIdRegex = new Regex(idRules.GetProperty("actionIdPattern").GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            var semverRegex = new Regex(idRules.GetProperty("semverPattern").GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

            if (root.TryGetProperty("format", out var formatEl) && formatEl.GetString() != contract.GetProperty("acceptedCustomManifestFormat").GetString())
            {
                errors.Add("MANIFEST_UNSUPPORTED_FORMAT");
            }

            if (root.TryGetProperty("schemaVersion", out var schemaVerEl) &&
                !GetStringArray(contract, "supportedSchemaVersions").Contains(schemaVerEl.GetString() ?? string.Empty))
            {
                errors.Add("MANIFEST_UNSUPPORTED_SCHEMA_VERSION");
            }

            if (root.TryGetProperty("manifestId", out var manifestIdEl) && !manifestIdRegex.IsMatch(manifestIdEl.GetString() ?? string.Empty))
            {
                errors.Add("MANIFEST_INVALID_IDENTIFIER");
            }

            if (root.TryGetProperty("version", out var versionEl) && !semverRegex.IsMatch(versionEl.GetString() ?? string.Empty))
            {
                errors.Add("MANIFEST_INVALID_VERSION");
            }

            var allowedRuntimes = GetStringArray(contract, "implementationRuntimes").ToHashSet(StringComparer.Ordinal);
            var allowedPlatforms = GetStringArray(contract, "hostPlatforms").ToHashSet(StringComparer.Ordinal);
            var allowedFamilies = contract.GetProperty("integrationFamilies")
                .EnumerateArray()
                .ToDictionary(f => f.GetProperty("id").GetString()!, StringComparer.Ordinal);
            var allowedCapabilities = GetStringArray(contract.GetProperty("capabilityPolicy"), "allowedDeclaredCapabilities").ToHashSet(StringComparer.Ordinal);
            var maxRegexLen = contract.GetProperty("regexSafety").GetProperty("maxPatternLength").GetInt32();

            string? declaredPackageId = null;
            var declaredPackagePlatforms = new List<string>();
            var hasRequiredRuntimeVersion = false;
            if (root.TryGetProperty("package", out var pkg) && pkg.ValueKind == JsonValueKind.Object)
            {
                declaredPackageId = pkg.TryGetProperty("packageId", out var pid) ? pid.GetString() : null;
                hasRequiredRuntimeVersion = pkg.TryGetProperty("requiredRuntimeVersion", out var rrv) &&
                                            rrv.ValueKind == JsonValueKind.String &&
                                            !string.IsNullOrWhiteSpace(rrv.GetString());
                var distType = pkg.TryGetProperty("distributionType", out var dt) ? dt.GetString() : null;
                var runtime = pkg.TryGetProperty("runtime", out var rt) ? rt.GetString() : null;
                var entrypointKind = pkg.TryGetProperty("entrypoint", out var ep) && ep.TryGetProperty("kind", out var epk)
                    ? epk.GetString()
                    : null;

                if (runtime is not null && !allowedRuntimes.Contains(runtime))
                {
                    errors.Add("MANIFEST_INCOMPATIBLE_VERSION");
                }

                if (pkg.TryGetProperty("supportedPlatforms", out var plats) && plats.ValueKind == JsonValueKind.Array)
                {
                    foreach (var p in plats.EnumerateArray())
                    {
                        var platName = p.GetString() ?? string.Empty;
                        declaredPackagePlatforms.Add(platName);
                        if (!allowedPlatforms.Contains(platName))
                        {
                            errors.Add("MANIFEST_INCOMPATIBLE_VERSION");
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(distType) &&
                    contract.TryGetProperty("packageDistributionModels", out var models) &&
                    models.TryGetProperty(distType, out var modelRule))
                {
                    var allowedModelRuntimes = GetStringArray(modelRule, "allowedRuntimes");
                    if (runtime is not null && !allowedModelRuntimes.Contains(runtime))
                    {
                        errors.Add("MANIFEST_INCOMPATIBLE_VERSION");
                    }

                    var allowedEntrypoints = GetStringArray(modelRule, "allowedEntrypointKinds");
                    if (entrypointKind is not null && !allowedEntrypoints.Contains(entrypointKind))
                    {
                        errors.Add("MANIFEST_INVALID_PACKAGE_BINDING");
                    }

                    var disallowedPlatforms = GetStringArray(modelRule, "disallowedPlatforms");
                    if (declaredPackagePlatforms.Any(p => disallowedPlatforms.Contains(p)))
                    {
                        errors.Add("MANIFEST_INCOMPATIBLE_VERSION");
                    }
                }
            }

            if (root.TryGetProperty("actions", out var actions) && actions.ValueKind == JsonValueKind.Array)
            {
                if (actions.GetArrayLength() > limits.GetProperty("maxActionsPerManifest").GetInt32())
                {
                    errors.Add("MANIFEST_LIMIT_EXCEEDED");
                }

                var seenActionIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var action in actions.EnumerateArray())
                {
                    var actionId = action.TryGetProperty("id", out var aid) ? aid.GetString() ?? string.Empty : string.Empty;
                    if (!actionIdRegex.IsMatch(actionId))
                    {
                        errors.Add("MANIFEST_INVALID_IDENTIFIER");
                    }
                    else if (!seenActionIds.Add(actionId))
                    {
                        errors.Add("MANIFEST_DUPLICATE_ACTION_ID");
                    }

                    var familyId = action.TryGetProperty("integrationFamily", out var fam) ? fam.GetString() ?? string.Empty : string.Empty;
                    if (!allowedFamilies.TryGetValue(familyId, out var familySpec))
                    {
                        errors.Add("MANIFEST_UNSUPPORTED_INTEGRATION_FAMILY");
                    }
                    else if (familySpec.TryGetProperty("driver", out var expectedDriverEl))
                    {
                        if (!hasRequiredRuntimeVersion)
                        {
                            errors.Add("MANIFEST_MISSING_REQUIRED_FIELD");
                        }

                        var allowedHostPlats = GetStringArray(familySpec, "allowedHostPlatforms");
                        if (declaredPackagePlatforms.Count == 0 || declaredPackagePlatforms.Any(p => !allowedHostPlats.Contains(p)))
                        {
                            errors.Add("MANIFEST_INCOMPATIBLE_VERSION");
                        }

                        if (!action.TryGetProperty("driverRequirements", out var driverReq) || driverReq.ValueKind != JsonValueKind.Object)
                        {
                            errors.Add("MANIFEST_MISSING_REQUIRED_FIELD");
                        }
                        else
                        {
                            var expectedFramework = familySpec.GetProperty("framework").GetString();
                            var expectedDriver = expectedDriverEl.GetString();
                            var actualFramework = driverReq.TryGetProperty("framework", out var fw) ? fw.GetString() : null;
                            var actualDriver = driverReq.TryGetProperty("driver", out var dr) ? dr.GetString() : null;
                            if (!string.Equals(expectedFramework, actualFramework, StringComparison.Ordinal) ||
                                !string.Equals(expectedDriver, actualDriver, StringComparison.Ordinal))
                            {
                                errors.Add("MANIFEST_INVALID_PACKAGE_BINDING");
                            }

                            var requiredPerms = GetStringArray(familySpec, "requiredPermissions");
                            var actualPerms = driverReq.TryGetProperty("requiredPermissions", out var rp) && rp.ValueKind == JsonValueKind.Array
                                ? rp.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal)
                                : [];
                            if (requiredPerms.Any(reqPerm => !actualPerms.Contains(reqPerm)))
                            {
                                errors.Add("MANIFEST_MISSING_REQUIRED_FIELD");
                            }
                        }
                    }

                    if (action.TryGetProperty("implementationBinding", out var binding) && binding.ValueKind == JsonValueKind.Object)
                    {
                        var bindingPkg = binding.TryGetProperty("packageId", out var bpid) ? bpid.GetString() : null;
                        if (string.IsNullOrWhiteSpace(bindingPkg) || !string.Equals(bindingPkg, declaredPackageId, StringComparison.Ordinal))
                        {
                            errors.Add("MANIFEST_INVALID_PACKAGE_BINDING");
                        }
                    }
                    else
                    {
                        errors.Add("MANIFEST_INVALID_PACKAGE_BINDING");
                    }

                    if (action.TryGetProperty("capabilities", out var caps) && caps.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var cap in caps.EnumerateArray())
                        {
                            if (!allowedCapabilities.Contains(cap.GetString() ?? string.Empty))
                            {
                                errors.Add("MANIFEST_PROHIBITED_CAPABILITY");
                            }
                        }
                    }

                    if (action.TryGetProperty("inputs", out var inputs) && inputs.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var input in inputs.EnumerateArray())
                        {
                            if (input.TryGetProperty("stringConstraints", out var sc) &&
                                sc.ValueKind == JsonValueKind.Object &&
                                sc.TryGetProperty("regex", out var regexEl) &&
                                regexEl.ValueKind == JsonValueKind.String)
                            {
                                var pattern = regexEl.GetString() ?? string.Empty;
                                if (!IsSafeRegex(pattern, maxRegexLen))
                                {
                                    errors.Add("MANIFEST_UNSAFE_REGEX");
                                }
                            }
                        }
                    }
                }
            }
        }

        return errors;
    }

    /// <summary>
    /// Enforces regex length, prohibited ReDoS constructs, and <see cref="RegexOptions.NonBacktracking"/> compilation.
    /// </summary>
    /// <param name="pattern">The candidate regex pattern.</param>
    /// <param name="maxLength">The maximum permitted pattern length.</param>
    /// <returns><see langword="true"/> when safe; otherwise <see langword="false"/>.</returns>
    private static bool IsSafeRegex(string pattern, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > maxLength)
        {
            return false;
        }

        if (Regex.IsMatch(pattern, @"\([^)]*[+*][^)]*\)[+*{]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
        {
            return false;
        }

        try
        {
            _ = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Loads and parses <c>manifest/automaui.manifest.json</c> from the repository root.
    /// </summary>
    /// <returns>The parsed <see cref="JsonDocument"/>.</returns>
    private static JsonDocument LoadManifestDocument()
    {
        var path = Path.Combine(ResolveRepositoryRoot(), "manifest", "automaui.manifest.json");
        Assert.True(File.Exists(path), $"Canonical manifest file not found at {path}.");
        var json = File.ReadAllText(path);
        return JsonDocument.Parse(json);
    }

    /// <summary>
    /// Walks parent directories from the test execution directory until <c>AutoMAUI.slnx</c> is located.
    /// </summary>
    /// <returns>The absolute path to the repository root directory.</returns>
    private static string ResolveRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "AutoMAUI.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing AutoMAUI.slnx.");
    }

    /// <summary>
    /// Reads a required non-empty string property from a JSON object.
    /// </summary>
    /// <param name="element">The parent JSON object.</param>
    /// <param name="propertyName">The property name to read.</param>
    /// <returns>The non-empty string value.</returns>
    private static string GetRequiredString(JsonElement element, string propertyName)
    {
        Assert.True(element.TryGetProperty(propertyName, out var prop), $"Missing required property '{propertyName}'.");
        Assert.Equal(JsonValueKind.String, prop.ValueKind);
        var value = prop.GetString();
        Assert.False(string.IsNullOrWhiteSpace(value), $"Property '{propertyName}' must not be blank.");
        return value!;
    }

    /// <summary>
    /// Reads a required JSON object property.
    /// </summary>
    /// <param name="element">The parent JSON object.</param>
    /// <param name="propertyName">The property name to read.</param>
    /// <returns>The nested JSON object.</returns>
    private static JsonElement GetRequiredObject(JsonElement element, string propertyName)
    {
        Assert.True(element.TryGetProperty(propertyName, out var prop), $"Missing required object '{propertyName}'.");
        Assert.Equal(JsonValueKind.Object, prop.ValueKind);
        return prop;
    }

    /// <summary>
    /// Reads a required string array property.
    /// </summary>
    /// <param name="element">The parent JSON object.</param>
    /// <param name="propertyName">The property name to read.</param>
    /// <returns>The list of string items.</returns>
    private static IReadOnlyList<string> GetStringArray(JsonElement element, string propertyName)
    {
        Assert.True(element.TryGetProperty(propertyName, out var prop), $"Missing required array '{propertyName}'.");
        Assert.Equal(JsonValueKind.Array, prop.ValueKind);
        return prop.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToList();
    }

    /// <summary>
    /// Asserts that a version string conforms to Semantic Versioning 2.0.0.
    /// </summary>
    /// <param name="version">The version string to validate.</param>
    private static void AssertValidSemVer(string version)
    {
        Assert.Matches(SemVerRegex, version);
    }
}
