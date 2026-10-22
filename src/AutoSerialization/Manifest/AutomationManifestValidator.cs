using System.Text.Json;
using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Implements deterministic validation of automation manifests (index.json) according to the v0 format specification.
/// Validates manifest identity, entrypoints, dependencies, settings, variables, secrets, and assets without side effects.
/// </summary>
public sealed class AutomationManifestValidator : IAutomationManifestValidator
{
    private static readonly Regex IdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PackageIdentityRegex = new(
        @"^[A-Za-z0-9_]+([A-Za-z0-9_.-]*[A-Za-z0-9_]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> DisallowedSecretFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "value", "secretValue", "password", "token", "apiKey", "credential", "secret"
    };

    public PackageValidationResult Validate(
        AutomationManifest manifest,
        ManifestValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        options ??= new ManifestValidationOptions();

        var result = new PackageValidationResult();

        // 1. Format version and compatibility
        ValidateFormatVersion(manifest.FormatVersion, options, result);

        // 2. Identity and package version
        ValidateIdentity(manifest, options, result);

        // 3. Entrypoints
        ValidateEntrypoints(manifest, options, result);

        // 4. Execution settings
        ValidateExecutionSettings(manifest.Execution, options, result);

        // 5. Dependencies
        ValidateDependencies(manifest.Dependencies, options, result);

        // 6. Variables
        ValidateVariables(manifest.Variables, options, result);

        // 7. Environment variables
        ValidateEnvironment(manifest.Environment, options, result);

        // 8. Secrets (and check for forbidden secret values)
        ValidateSecrets(manifest.Secrets, options, result);
        CheckAdditionalDataForSecretValues(manifest.AdditionalData, options, result);

        // 9. Assets
        ValidateAssets(manifest.Assets, options, result);

        return result;
    }

    public PackageValidationResult Validate(
        string indexJsonText,
        ManifestValidationOptions? options = null)
    {
        options ??= new ManifestValidationOptions();
        var result = new PackageValidationResult();

        if (string.IsNullOrWhiteSpace(indexJsonText))
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                "Root manifest 'index.json' is empty or whitespace.",
                options.SourcePath);
            return result;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(indexJsonText, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Root manifest 'index.json' contains invalid JSON: {ex.Message}",
                options.SourcePath);
            return result;
        }

        using (doc)
        {
            return Validate(doc, options);
        }
    }

    public PackageValidationResult Validate(
        JsonDocument document,
        ManifestValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new ManifestValidationOptions();

        var result = new PackageValidationResult();

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJsonShape,
                $"Root manifest 'index.json' root must be a JSON object, but found {document.RootElement.ValueKind}.",
                options.SourcePath);
            return result;
        }

        // Structural check for forbidden secret values in raw JSON
        CheckJsonElementForSecretValues(document.RootElement, options, result);

        // Deserialize and perform semantic validation
        try
        {
            string rawJson = document.RootElement.GetRawText();
            var manifest = AutomationManifestSerializer.Deserialize(rawJson);
            var semanticResult = Validate(manifest, options);
            foreach (var diag in semanticResult.Diagnostics)
            {
                result.AddDiagnostic(diag);
            }
        }
        catch (JsonException ex)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Failed to deserialize manifest 'index.json': {ex.Message}",
                options.SourcePath);
        }

        return result;
    }

    private static void ValidateFormatVersion(
        string formatVersion,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (!options.ValidateFormatVersion) return;

        if (string.IsNullOrWhiteSpace(formatVersion))
        {
            result.AddError(
                DiagnosticCodes.MissingFormatVersion,
                "Root manifest 'index.json' is missing required property 'formatVersion'.",
                options.SourcePath);
            return;
        }

        var compat = PackageFormatPolicy.CheckCompatibility(
            formatVersion,
            options.SupportedFormatVersions,
            options.Migrators,
            options.SourcePath);

        if (!compat.IsCompatible && compat.Diagnostic != null)
        {
            result.AddDiagnostic(compat.Diagnostic);
        }
    }

    private static void ValidateIdentity(
        AutomationManifest manifest,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        // Automation Identity (id)
        if (string.IsNullOrWhiteSpace(manifest.Id))
        {
            if (options.RequireIdentity)
            {
                result.AddError(
                    DiagnosticCodes.MissingPackageIdentity,
                    "Package identity 'id' is required in 'index.json'.",
                    options.SourcePath);
            }
        }
        else
        {
            if (!PackageVersionRangeHelper.IsValidPackageId(manifest.Id))
            {
                result.AddError(
                    DiagnosticCodes.InvalidPackageIdentity,
                    $"Package identity '{manifest.Id}' in 'index.json' is invalid. Identity must contain only letters, numbers, dots, hyphens, and underscores, without consecutive dots.",
                    options.SourcePath);
            }
        }

        // Automation Package Version (version)
        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            if (options.RequireIdentity)
            {
                result.AddError(
                    DiagnosticCodes.MissingPackageVersion,
                    "Package version 'version' is required in 'index.json'.",
                    options.SourcePath);
            }
        }
        else
        {
            if (!PackageVersionRangeHelper.IsValidSingleVersion(manifest.Version))
            {
                result.AddError(
                    DiagnosticCodes.InvalidPackageVersion,
                    $"Package version '{manifest.Version}' in 'index.json' is not a valid version string.",
                    options.SourcePath);
            }
        }
    }

    private static void ValidateEntrypoints(
        AutomationManifest manifest,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        var allEntrypoints = new List<AutomationEntrypoint>();
        if (manifest.Entrypoint != null)
        {
            allEntrypoints.Add(manifest.Entrypoint);
        }
        if (manifest.Entrypoints != null)
        {
            allEntrypoints.AddRange(manifest.Entrypoints);
        }

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var ep in allEntrypoints)
        {
            if (string.IsNullOrWhiteSpace(ep.Kind))
            {
                result.AddError(
                    DiagnosticCodes.InvalidEntrypoint,
                    "Entrypoint declaration must specify a non-empty 'kind'.",
                    options.SourcePath);
            }
            else if (!options.SupportedEntrypointKinds.Contains(ep.Kind))
            {
                result.AddError(
                    DiagnosticCodes.UnsupportedEntrypointKind,
                    $"Unsupported entrypoint kind '{ep.Kind}'. Supported kinds: {string.Join(", ", options.SupportedEntrypointKinds)}.",
                    options.SourcePath);
            }

            if (string.IsNullOrWhiteSpace(ep.Path))
            {
                result.AddError(
                    DiagnosticCodes.InvalidEntrypoint,
                    "Entrypoint declaration must specify a non-empty 'path'.",
                    options.SourcePath);
                continue;
            }

            if (!PackagePathHelper.ValidateAndNormalizePath(ep.Path, out var normalizedPath, out var pathDiags))
            {
                foreach (var diag in pathDiags)
                {
                    result.AddError(
                        DiagnosticCodes.InvalidEntrypointPath,
                        $"Entrypoint path '{ep.Path}' is unsafe or malformed: {diag.Message}",
                        ep.Path);
                }
                continue;
            }

            if (normalizedPath != null)
            {
                seenPaths.Add(normalizedPath);

                if (options.FileExists != null && !options.FileExists(normalizedPath))
                {
                    result.AddError(
                        DiagnosticCodes.EntrypointNotFound,
                        $"The entrypoint file '{normalizedPath}' referenced in 'index.json' was not found in the package.",
                        normalizedPath);
                }
            }
        }
    }

    private static void ValidateExecutionSettings(
        AutomationExecutionSettings? execution,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (execution == null) return;

        if (execution.TimeoutSeconds.HasValue && execution.TimeoutSeconds.Value <= 0)
        {
            result.AddError(
                DiagnosticCodes.InvalidExecutionSettings,
                $"Execution timeoutSeconds ({execution.TimeoutSeconds.Value}) must be greater than zero.",
                options.SourcePath);
        }

        if (execution.Concurrency.HasValue && execution.Concurrency.Value <= 0)
        {
            result.AddError(
                DiagnosticCodes.InvalidExecutionSettings,
                $"Execution concurrency ({execution.Concurrency.Value}) must be greater than zero.",
                options.SourcePath);
        }

        if (execution.TargetFramework != null && string.IsNullOrWhiteSpace(execution.TargetFramework))
        {
            result.AddError(
                DiagnosticCodes.InvalidExecutionSettings,
                "Execution targetFramework cannot be empty or whitespace when specified.",
                options.SourcePath);
        }
    }

    private static void ValidateDependencies(
        IReadOnlyList<AutomationDependency>? dependencies,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (dependencies == null || dependencies.Count == 0) return;

        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dep in dependencies)
        {
            if (string.IsNullOrWhiteSpace(dep.Id))
            {
                result.AddError(
                    DiagnosticCodes.InvalidDependency,
                    "Service package dependency must specify a non-empty 'id'.",
                    options.SourcePath);
                continue;
            }

            // Distinguish runtime service package from authoring SDK (Issue #17)
            if (string.Equals(dep.Id, "AutoPackages.Abstractions", StringComparison.OrdinalIgnoreCase))
            {
                result.AddError(
                    DiagnosticCodes.SdkReferencedAsServiceDependency,
                    "AutoPackages.Abstractions is a build-time authoring SDK and cannot be declared as a runtime service dependency in 'index.json'.",
                    dep.Id);
                continue;
            }

            if (!PackageVersionRangeHelper.IsValidPackageId(dep.Id))
            {
                result.AddError(
                    DiagnosticCodes.InvalidDependency,
                    $"Dependency package ID '{dep.Id}' is invalid according to package naming conventions.",
                    dep.Id);
                continue;
            }

            if (string.IsNullOrWhiteSpace(dep.Version))
            {
                result.AddError(
                    DiagnosticCodes.InvalidDependencyVersion,
                    $"Dependency '{dep.Id}' must declare a version or version constraint.",
                    dep.Id);
            }
            else if (!PackageVersionRangeHelper.IsValidVersionOrRange(dep.Version, out var verErr))
            {
                result.AddError(
                    DiagnosticCodes.InvalidDependencyVersion,
                    $"Dependency '{dep.Id}' has an invalid version constraint '{dep.Version}': {verErr}",
                    dep.Id);
            }

            // Validate source URI if provided
            if (!string.IsNullOrWhiteSpace(dep.Source))
            {
                if (dep.Source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    dep.Source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Uri.TryCreate(dep.Source, UriKind.Absolute, out var uri))
                    {
                        result.AddError(
                            DiagnosticCodes.InvalidDependencySource,
                            $"Dependency '{dep.Id}' source URL '{dep.Source}' is not a valid absolute URI.",
                            dep.Id);
                    }
                    else if (!string.IsNullOrEmpty(uri.UserInfo))
                    {
                        result.AddError(
                            DiagnosticCodes.SecretValueNotAllowed,
                            $"Dependency '{dep.Id}' source URL must not contain embedded user credentials.",
                            dep.Id);
                    }
                }
            }

            // Duplicate / Conflicting check
            if (seen.TryGetValue(dep.Id, out var existingVer))
            {
                if (string.Equals(existingVer, dep.Version, StringComparison.OrdinalIgnoreCase))
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateDependency,
                        $"Duplicate dependency declaration for package '{dep.Id}'.",
                        dep.Id);
                }
                else
                {
                    result.AddError(
                        DiagnosticCodes.ConflictingDependency,
                        $"Conflicting version constraints declared for dependency '{dep.Id}': '{existingVer}' and '{dep.Version}'.",
                        dep.Id);
                }
            }
            else
            {
                seen[dep.Id] = dep.Version ?? string.Empty;
            }
        }
    }

    private static void ValidateVariables(
        IReadOnlyList<AutomationVariableDeclaration>? variables,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (variables == null || variables.Count == 0) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var v in variables)
        {
            if (string.IsNullOrWhiteSpace(v.Name) || !IdentifierRegex.IsMatch(v.Name))
            {
                result.AddError(
                    DiagnosticCodes.InvalidVariableDeclaration,
                    $"Variable name '{v.Name}' is invalid. Variable names must be valid identifiers starting with a letter or underscore.",
                    v.Name);
                continue;
            }

            if (!seen.Add(v.Name))
            {
                result.AddError(
                    DiagnosticCodes.DuplicateVariableDeclaration,
                    $"Duplicate variable declaration '{v.Name}'.",
                    v.Name);
            }

            if (string.IsNullOrWhiteSpace(v.Type) || !options.SupportedVariableTypes.Contains(v.Type))
            {
                result.AddError(
                    DiagnosticCodes.InvalidVariableDeclaration,
                    $"Variable '{v.Name}' declares unsupported type '{v.Type}'.",
                    v.Name);
            }
        }
    }

    private static void ValidateEnvironment(
        IReadOnlyList<AutomationEnvironmentVariableDeclaration>? environment,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (environment == null || environment.Count == 0) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var env in environment)
        {
            if (string.IsNullOrWhiteSpace(env.Name) || !IdentifierRegex.IsMatch(env.Name))
            {
                result.AddError(
                    DiagnosticCodes.InvalidEnvironmentDeclaration,
                    $"Environment variable name '{env.Name}' is invalid. Must be a valid identifier.",
                    env.Name);
                continue;
            }

            if (!seen.Add(env.Name))
            {
                result.AddError(
                    DiagnosticCodes.DuplicateEnvironmentDeclaration,
                    $"Duplicate environment variable declaration '{env.Name}'.",
                    env.Name);
            }
        }
    }

    private static void ValidateSecrets(
        IReadOnlyList<AutomationSecretDeclaration>? secrets,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (secrets == null || secrets.Count == 0) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in secrets)
        {
            if (string.IsNullOrWhiteSpace(s.Name) || !IdentifierRegex.IsMatch(s.Name))
            {
                result.AddError(
                    DiagnosticCodes.InvalidSecretDeclaration,
                    $"Secret name '{s.Name}' is invalid. Secret names must be valid identifiers.",
                    s.Name);
                continue;
            }

            if (!seen.Add(s.Name))
            {
                result.AddError(
                    DiagnosticCodes.DuplicateSecretDeclaration,
                    $"Duplicate secret declaration '{s.Name}'.",
                    s.Name);
            }
        }
    }

    private static void ValidateAssets(
        IReadOnlyList<AutomationAssetDeclaration>? assets,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (assets == null || assets.Count == 0) return;

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var a in assets)
        {
            if (string.IsNullOrWhiteSpace(a.Name))
            {
                result.AddError(
                    DiagnosticCodes.InvalidAssetDeclaration,
                    "Asset declaration must specify a non-empty 'name'.",
                    options.SourcePath);
            }
            else if (!seenNames.Add(a.Name))
            {
                result.AddError(
                    DiagnosticCodes.DuplicateAssetDeclaration,
                    $"Duplicate asset declaration with name '{a.Name}'.",
                    a.Name);
            }

            if (string.IsNullOrWhiteSpace(a.Path))
            {
                result.AddError(
                    DiagnosticCodes.InvalidAssetDeclaration,
                    $"Asset '{a.Name}' must declare a relative 'path'.",
                    a.Name);
                continue;
            }

            if (!PackagePathHelper.ValidateAndNormalizePath(a.Path, out var normalizedPath, out var pathDiags))
            {
                foreach (var diag in pathDiags)
                {
                    result.AddError(
                        DiagnosticCodes.InvalidAssetPath,
                        $"Asset path '{a.Path}' is unsafe or malformed: {diag.Message}",
                        a.Path);
                }
                continue;
            }

            if (normalizedPath != null)
            {
                if (!seenPaths.Add(normalizedPath))
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateAssetDeclaration,
                        $"Duplicate asset declaration referencing path '{normalizedPath}'.",
                        normalizedPath);
                }
                else if (options.FileExists != null && !options.FileExists(normalizedPath))
                {
                    result.AddError(
                        DiagnosticCodes.AssetNotFound,
                        $"Asset file '{normalizedPath}' declared in 'index.json' was not found in the package.",
                        normalizedPath);
                }
            }
        }
    }

    private static void CheckJsonElementForSecretValues(
        JsonElement root,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        // Check root-level properties for secret values
        foreach (var prop in root.EnumerateObject())
        {
            if (DisallowedSecretFieldNames.Contains(prop.Name))
            {
                result.AddError(
                    DiagnosticCodes.SecretValueNotAllowed,
                    $"The manifest must not store secret values or credentials (property '{prop.Name}' found at manifest root).",
                    options.SourcePath);
            }
        }

        // Check inside "secrets" property if it exists
        if (root.TryGetProperty("secrets", out var secProp))
        {
            if (secProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in secProp.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in item.EnumerateObject())
                        {
                            if (DisallowedSecretFieldNames.Contains(p.Name))
                            {
                                string secName = item.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                                result.AddError(
                                    DiagnosticCodes.SecretValueNotAllowed,
                                    $"Secret declaration '{secName}' must not store secret values or credentials (found property '{p.Name}').",
                                    secName);
                            }
                        }
                    }
                }
            }
            else if (secProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in secProp.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in prop.Value.EnumerateObject())
                        {
                            if (DisallowedSecretFieldNames.Contains(p.Name))
                            {
                                result.AddError(
                                    DiagnosticCodes.SecretValueNotAllowed,
                                    $"Secret declaration '{prop.Name}' must not store secret values or credentials (found property '{p.Name}').",
                                    prop.Name);
                            }
                        }
                    }
                }
            }
        }
    }

    private static void CheckAdditionalDataForSecretValues(
        IDictionary<string, object?> additionalData,
        ManifestValidationOptions options,
        PackageValidationResult result)
    {
        if (additionalData == null) return;

        foreach (var (key, _) in additionalData)
        {
            if (DisallowedSecretFieldNames.Contains(key))
            {
                result.AddError(
                    DiagnosticCodes.SecretValueNotAllowed,
                    $"The manifest must not store secret values or credentials (found '{key}' in manifest metadata).",
                    options.SourcePath);
            }
        }
    }
}
