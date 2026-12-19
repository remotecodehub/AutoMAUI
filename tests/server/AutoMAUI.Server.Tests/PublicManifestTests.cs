using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Validates the canonical public AutoMAUI manifest (<c>manifest/automaui.manifest.json</c>)
/// and its GitHub Pages publication workflow offline using standard .NET JSON parsing.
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
        Assert.Equal("https://manifest.automaui.tech/automaui.manifest.json", GetRequiredString(root, "canonicalUrl"));
        Assert.Contains("{manifestVersion}", GetRequiredString(root, "versionedUrlTemplate"), StringComparison.Ordinal);

        var publication = GetRequiredObject(root, "publication");
        Assert.Equal("remotecodehub", GetRequiredString(publication, "publisher"));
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
    /// Verifies built-in <c>server-api</c> and <c>maui-clients</c> component definitions, compatibility metadata,
    /// distinct deployment/installation lifecycles, and internal references.
    /// </summary>
    [Fact]
    public void BuiltInComponents_DefineServerApiAndMauiClientsWithValidInternalReferences()
    {
        using var document = LoadManifestDocument();
        var root = document.RootElement;
        var canonicalUrl = GetRequiredString(root, "canonicalUrl");
        var builtInPackage = GetRequiredObject(root, "builtInPackage");

        Assert.Equal("automaui.core", GetRequiredString(builtInPackage, "packageId"));
        Assert.Equal("built-in", GetRequiredString(builtInPackage, "packageKind"));
        AssertValidSemVer(GetRequiredString(builtInPackage, "version"));
        Assert.True(builtInPackage.GetProperty("distinguishesFromCustomPackages").GetBoolean());

        var components = builtInPackage.GetProperty("components");
        Assert.Equal(JsonValueKind.Array, components.ValueKind);

        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var component in components.EnumerateArray())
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

        Assert.True(byId.ContainsKey("server-api"), "Missing built-in 'server-api' component.");
        Assert.True(byId.ContainsKey("maui-clients"), "Missing built-in 'maui-clients' component.");

        var serverApi = byId["server-api"];
        var mauiClients = byId["maui-clients"];

        var serverLifecycle = GetRequiredString(GetRequiredObject(serverApi, "distribution"), "lifecycleBoundary");
        var clientLifecycle = GetRequiredString(GetRequiredObject(mauiClients, "distribution"), "lifecycleBoundary");
        Assert.NotEqual(serverLifecycle, clientLifecycle);

        var clientCompatibility = GetRequiredObject(mauiClients, "compatibility");
        var targetServerId = GetRequiredString(clientCompatibility, "communicatesWithComponentId");
        Assert.True(byId.ContainsKey(targetServerId), $"Client references unknown component '{targetServerId}'.");
        Assert.Equal("server-api", targetServerId);
        Assert.Equal(canonicalUrl, GetRequiredString(clientCompatibility, "manifestDiscoveryUrl"));

        var serverSupportedSchemas = GetStringArray(
            GetRequiredObject(serverApi, "compatibility"),
            "supportedCustomManifestSchemaVersions");
        var validationSupportedSchemas = GetStringArray(
            GetRequiredObject(root, "manifestValidation"),
            "supportedSchemaVersions");
        Assert.Equal(validationSupportedSchemas, serverSupportedSchemas);
    }

    /// <summary>
    /// Verifies the <c>manifestValidation</c> sub-manifest defines language-neutral contracts, integration families,
    /// bounded limits, structured constraints, regex/ReDoS safety, capability boundaries, and machine-readable error codes.
    /// </summary>
    [Fact]
    public void ManifestValidationSubManifest_DefinesCompleteContractSecurityLimitsAndErrorCodes()
    {
        using var document = LoadManifestDocument();
        var validation = GetRequiredObject(document.RootElement, "manifestValidation");

        Assert.Equal("automaui.custom-action.manifest", GetRequiredString(validation, "acceptedCustomManifestFormat"));
        var currentSchema = GetRequiredString(validation, "currentSchemaVersion");
        AssertValidSemVer(currentSchema);
        var supportedSchemas = GetStringArray(validation, "supportedSchemaVersions");
        Assert.Contains(currentSchema, supportedSchemas);
        Assert.True(validation.GetProperty("languageNeutral").GetBoolean());
        Assert.Equal("reject", GetRequiredString(validation, "unknownFieldsPolicy"));

        var limits = GetRequiredObject(validation, "limits");
        foreach (var limitProp in limits.EnumerateObject())
        {
            Assert.True(limitProp.Value.GetInt32() > 0, $"Limit '{limitProp.Name}' must be positive.");
        }

        Assert.True(limits.GetProperty("maxPayloadBytes").GetInt32() <= 1_048_576);
        Assert.True(limits.GetProperty("maxRegexPatternLength").GetInt32() <= 512);

        var identifierRules = GetRequiredObject(validation, "identifierRules");
        foreach (var rule in identifierRules.EnumerateObject())
        {
            var pattern = rule.Value.GetString();
            Assert.False(string.IsNullOrWhiteSpace(pattern));
            _ = new Regex(pattern!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }

        var familyIds = validation.GetProperty("integrationFamilies")
            .EnumerateArray()
            .Select(item => GetRequiredString(item, "id"))
            .ToList();

        Assert.Contains("selenium", familyIds);
        Assert.Contains("robot-framework", familyIds);
        Assert.Contains("http-rest", familyIds);
        Assert.Contains("cli-powershell", familyIds);
        Assert.Contains("cli-bash", familyIds);

        var parameterContract = GetRequiredObject(validation, "parameterContract");
        Assert.True(parameterContract.GetProperty("structuredConstraintsPreferred").GetBoolean());
        var paramTypes = GetStringArray(parameterContract, "supportedTypes");
        Assert.Contains("string", paramTypes);
        Assert.Contains("integer", paramTypes);
        Assert.Contains("number", paramTypes);
        Assert.Contains("boolean", paramTypes);

        var regexSafety = GetRequiredObject(validation, "regexSafety");
        Assert.True(regexSafety.GetProperty("preferStructuredConstraints").GetBoolean());
        Assert.True(regexSafety.GetProperty("requireNonBacktrackingEngine").GetBoolean());
        Assert.True(regexSafety.GetProperty("redosProtectionRequired").GetBoolean());
        Assert.True(regexSafety.GetProperty("maxPatternLength").GetInt32() > 0);
        Assert.True(regexSafety.GetProperty("maxMatchTimeoutMilliseconds").GetInt32() > 0);
        Assert.NotEmpty(GetStringArray(regexSafety, "prohibitedConstructs"));

        var capabilityPolicy = GetRequiredObject(validation, "capabilityPolicy");
        Assert.True(capabilityPolicy.GetProperty("manifestRegistrationDoesNotAuthorizeExecution").GetBoolean());
        Assert.True(capabilityPolicy.GetProperty("requireExplicitExecutionAdapter").GetBoolean());
        Assert.Contains("arbitrary-code-execution", GetStringArray(capabilityPolicy, "prohibitedCapabilities"));

        var errorCodes = validation.GetProperty("errorCodes")
            .EnumerateArray()
            .Select(item => GetRequiredString(item, "code"))
            .ToList();
        Assert.NotEmpty(errorCodes);
        Assert.Equal(errorCodes.Count, errorCodes.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("MANIFEST_UNSAFE_REGEX", errorCodes);
        Assert.Contains("MANIFEST_PROHIBITED_CAPABILITY", errorCodes);
        Assert.Contains("MANIFEST_UNSUPPORTED_SCHEMA_VERSION", errorCodes);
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
    /// <returns>The list of non-empty string items.</returns>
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
