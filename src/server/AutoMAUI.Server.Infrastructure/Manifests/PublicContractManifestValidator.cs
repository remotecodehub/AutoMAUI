using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Validates untrusted custom action manifest documents against the canonical public <c>manifestValidation</c> contract,
/// combining Draft 2020-12 JSON Schema validation with strict semantic, compatibility, and ReDoS safety enforcement.
/// </summary>
/// <param name="schemaProvider">The version-aware public manifest schema provider.</param>
/// <param name="options">Configured manifest registry options.</param>
internal sealed class PublicContractManifestValidator(
    IManifestSchemaProvider schemaProvider,
    IOptions<ManifestRegistryOptions> options) : ICustomManifestValidator
{
    /// <summary>
    /// Strict JSON parser options enforcing bounded depth and rejecting comments and trailing commas.
    /// </summary>
    private static readonly JsonDocumentOptions StrictJsonOptions = new()
    {
        MaxDepth = 32,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow
    };

    /// <summary>
    /// Validates a raw UTF-8 custom action manifest JSON payload against the public manifest contract.
    /// </summary>
    /// <param name="rawManifestJson">The untrusted raw manifest JSON.</param>
    /// <param name="cancellationToken">A token that cancels validation.</param>
    /// <returns>A <see cref="ParsedManifestValidationResult"/> containing diagnostics, schema provenance, and parsed metadata.</returns>
    public async Task<ParsedManifestValidationResult> ValidateAsync(
        string rawManifestJson,
        CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var raw = rawManifestJson ?? string.Empty;

        // 1. Enforce configured payload size cap BEFORE any JSON parsing or schema loading.
        var byteCount = Encoding.UTF8.GetByteCount(raw);
        if (byteCount > settings.MaxSubmittedManifestBytes)
        {
            return new ParsedManifestValidationResult(
                ManifestValidationResult.Invalid(
                [
                    new ManifestValidationError(
                        "MANIFEST_PAYLOAD_TOO_LARGE",
                        "$",
                        $"Submitted manifest payload ({byteCount} bytes) exceeds maximum allowed size of {settings.MaxSubmittedManifestBytes} bytes.")
                ]),
                Document: null,
                SchemaSource: "PreParseLimit");
        }

        // 2. Strict JSON parse before inspecting schemaVersion.
        JsonDocument candidateDoc;
        try
        {
            candidateDoc = JsonDocument.Parse(raw, StrictJsonOptions);
        }
        catch (JsonException)
        {
            return new ParsedManifestValidationResult(
                ManifestValidationResult.Invalid(
                [
                    new ManifestValidationError(
                        "MANIFEST_INVALID_JSON",
                        "$",
                        "Submitted document is not valid UTF-8 JSON or exceeds maximum nesting depth.")
                ]),
                Document: null,
                SchemaSource: "PreParseLimit");
        }

        using (candidateDoc)
        {
            var root = candidateDoc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new ParsedManifestValidationResult(
                    ManifestValidationResult.Invalid(
                    [
                        new ManifestValidationError(
                            "MANIFEST_INVALID_JSON",
                            "$",
                            "Submitted manifest root must be a JSON object.")
                    ]),
                    Document: null,
                    SchemaSource: "PreParseLimit");
            }

            string? requestedSchemaVersion = root.TryGetProperty("schemaVersion", out var svEl) &&
                                             svEl.ValueKind == JsonValueKind.String
                ? svEl.GetString()
                : null;

            // 3. Acquire validated public contract snapshot.
            var snapshot = await schemaProvider.GetContractAsync(requestedSchemaVersion, cancellationToken);
            if (snapshot is null)
            {
                return new ParsedManifestValidationResult(
                    ManifestValidationResult.Invalid(
                    [
                        new ManifestValidationError(
                            "MANIFEST_SCHEMA_UNAVAILABLE",
                            "$.schemaVersion",
                            "No compatible public manifest validation schema is currently available.")
                    ]),
                    Document: null,
                    SchemaSource: "Unavailable");
            }

            using var contractDoc = JsonDocument.Parse(snapshot.ValidationContractJson, StrictJsonOptions);
            var contract = contractDoc.RootElement;

            var errors = new List<ManifestValidationError>();

            // Enforce contract-declared payload size limit too.
            if (contract.TryGetProperty("limits", out var limitsEl) &&
                limitsEl.TryGetProperty("maxPayloadBytes", out var contractMaxBytesEl) &&
                contractMaxBytesEl.TryGetInt32(out var contractMaxBytes) &&
                byteCount > contractMaxBytes)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_PAYLOAD_TOO_LARGE",
                    "$",
                    $"Submitted manifest payload ({byteCount} bytes) exceeds contract limit of {contractMaxBytes} bytes."));

                return new ParsedManifestValidationResult(
                    ManifestValidationResult.Invalid(errors, snapshot.CurrentSchemaVersion, snapshot.RootManifestVersion),
                    Document: null,
                    SchemaSource: snapshot.Source);
            }

            // 4. Explicit schema version check — never silently validate an unsupported schemaVersion against a different schema.
            if (!string.IsNullOrWhiteSpace(requestedSchemaVersion) &&
                !snapshot.SupportedSchemaVersions.Contains(requestedSchemaVersion, StringComparer.Ordinal))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_UNSUPPORTED_SCHEMA_VERSION",
                    "$.schemaVersion",
                    $"Schema version '{requestedSchemaVersion}' is not supported. Supported versions: {string.Join(", ", snapshot.SupportedSchemaVersions)}."));

                return new ParsedManifestValidationResult(
                    ManifestValidationResult.Invalid(errors, requestedSchemaVersion, snapshot.RootManifestVersion),
                    Document: null,
                    SchemaSource: snapshot.Source);
            }

            var schemaVersionUsed = !string.IsNullOrWhiteSpace(requestedSchemaVersion)
                ? requestedSchemaVersion
                : snapshot.CurrentSchemaVersion;

            // 5. Evaluate Draft 2020-12 JSON Schema directly from the loaded contract.
            var schema = contract.GetProperty("customActionManifestSchema");
            Draft202012SchemaEvaluator.Evaluate(root, schema, errors);

            // 6. Enforce cross-field semantic, compatibility, package-distribution, capability, and ReDoS rules.
            ValidateSemanticRules(root, contract, settings, errors);

            if (errors.Count > 0)
            {
                var deduplicated = errors
                    .DistinctBy(static e => (e.Code, e.Field, e.Message))
                    .ToArray();

                return new ParsedManifestValidationResult(
                    ManifestValidationResult.Invalid(deduplicated, schemaVersionUsed, snapshot.RootManifestVersion),
                    Document: null,
                    SchemaSource: snapshot.Source);
            }

            // 7. Parse validated JSON into strongly typed domain metadata.
            var parsed = ParseValidatedDocument(root, raw);
            return new ParsedManifestValidationResult(
                ManifestValidationResult.Valid(schemaVersionUsed, snapshot.RootManifestVersion),
                Document: parsed,
                SchemaSource: snapshot.Source);
        }
    }

    /// <summary>
    /// Enforces semantic and cross-field validation rules that go beyond JSON Schema structural checks.
    /// </summary>
    /// <param name="root">The candidate manifest root object.</param>
    /// <param name="contract">The loaded <c>manifestValidation</c> contract object.</param>
    /// <param name="settings">The configured registry options.</param>
    /// <param name="errors">The target list collecting diagnostics.</param>
    private static void ValidateSemanticRules(
        JsonElement root,
        JsonElement contract,
        ManifestRegistryOptions settings,
        List<ManifestValidationError> errors)
    {
        // Strict SemVer 2.0.0 checks (including pre-release leading-zero rejection).
        if (root.TryGetProperty("version", out var versionEl) && versionEl.ValueKind == JsonValueKind.String)
        {
            if (!SemanticVersion.TryParse(versionEl.GetString(), out _))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_VERSION",
                    "$.version",
                    "Manifest version must conform strictly to SemVer 2.0.0."));
            }
        }

        // Package cross-field checks.
        string? packageId = null;
        var packagePlatforms = new HashSet<string>(StringComparer.Ordinal);
        var hasRequiredRuntimeVersion = false;

        if (root.TryGetProperty("package", out var pkg) && pkg.ValueKind == JsonValueKind.Object)
        {
            packageId = GetOptionalString(pkg, "packageId");
            var pkgVersion = GetOptionalString(pkg, "version");
            if (pkgVersion is not null && !SemanticVersion.TryParse(pkgVersion, out _))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_VERSION",
                    "$.package.version",
                    "Package version must conform strictly to SemVer 2.0.0."));
            }

            hasRequiredRuntimeVersion = !string.IsNullOrWhiteSpace(GetOptionalString(pkg, "requiredRuntimeVersion"));

            if (pkg.TryGetProperty("supportedPlatforms", out var pkgPlats) && pkgPlats.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in pkgPlats.EnumerateArray())
                {
                    if (p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                    {
                        packagePlatforms.Add(p.GetString()!);
                    }
                }
            }

            var distType = GetOptionalString(pkg, "distributionType");
            var runtime = GetOptionalString(pkg, "runtime");
            string? entrypointKind = null;
            string? toolCommand = null;

            if (pkg.TryGetProperty("entrypoint", out var ep) && ep.ValueKind == JsonValueKind.Object)
            {
                entrypointKind = GetOptionalString(ep, "kind");
                toolCommand = GetOptionalString(ep, "toolCommand");
            }

            if (!string.IsNullOrWhiteSpace(distType) &&
                contract.TryGetProperty("packageDistributionModels", out var models) &&
                models.TryGetProperty(distType, out var modelRule))
            {
                var allowedRuntimes = GetStringArray(modelRule, "allowedRuntimes");
                if (runtime is not null && allowedRuntimes.Count > 0 && !allowedRuntimes.Contains(runtime, StringComparer.Ordinal))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INCOMPATIBLE_VERSION",
                        "$.package.runtime",
                        $"Runtime '{runtime}' is incompatible with distributionType '{distType}'."));
                }

                var allowedEntrypoints = GetStringArray(modelRule, "allowedEntrypointKinds");
                if (entrypointKind is not null && allowedEntrypoints.Count > 0 && !allowedEntrypoints.Contains(entrypointKind, StringComparer.Ordinal))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INVALID_PACKAGE_BINDING",
                        "$.package.entrypoint.kind",
                        $"Entrypoint kind '{entrypointKind}' is invalid for distributionType '{distType}'."));
                }

                var disallowedPlatforms = GetStringArray(modelRule, "disallowedPlatforms");
                foreach (var disallowed in packagePlatforms.Where(p => disallowedPlatforms.Contains(p, StringComparer.Ordinal)))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INCOMPATIBLE_VERSION",
                        "$.package.supportedPlatforms",
                        $"Platform '{disallowed}' is not supported for distributionType '{distType}'."));
                }
            }

            if (distType is "dotnet-tool" or "dnx-tool" && string.IsNullOrWhiteSpace(toolCommand))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_PACKAGE_BINDING",
                    "$.package.entrypoint.toolCommand",
                    $"Distribution type '{distType}' requires a non-empty 'entrypoint.toolCommand'."));
            }
        }

        // Compatibility checks.
        if (root.TryGetProperty("compatibility", out var compat) && compat.ValueKind == JsonValueKind.Object)
        {
            ValidateCompatibility(compat, packagePlatforms, settings, errors);
        }

        // Manifest-level deprecation checks.
        if (root.TryGetProperty("deprecation", out var rootDep) && rootDep.ValueKind == JsonValueKind.Object)
        {
            ValidateDeprecation(rootDep, "$.deprecation", errors);
        }

        // Actions semantic checks.
        var maxRegexLen = contract.TryGetProperty("regexSafety", out var regexSafety) &&
                          regexSafety.TryGetProperty("maxPatternLength", out var maxRegexEl) &&
                          maxRegexEl.TryGetInt32(out var maxLen)
            ? maxLen
            : 256;

        var maxDefaultLen = contract.TryGetProperty("limits", out var limitsEl) &&
                            limitsEl.TryGetProperty("maxDefaultValueLength", out var maxDefEl) &&
                            maxDefEl.TryGetInt32(out var defLen)
            ? defLen
            : 2048;

        var familySpecs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (contract.TryGetProperty("integrationFamilies", out var familiesEl) && familiesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var fam in familiesEl.EnumerateArray())
            {
                var id = GetOptionalString(fam, "id");
                if (!string.IsNullOrWhiteSpace(id))
                {
                    familySpecs[id] = fam;
                }
            }
        }

        var prohibitedCapabilities = contract.TryGetProperty("capabilityPolicy", out var capPolicy)
            ? GetStringArray(capPolicy, "prohibitedCapabilities").ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        if (root.TryGetProperty("actions", out var actionsEl) && actionsEl.ValueKind == JsonValueKind.Array)
        {
            var seenActionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var index = 0;

            foreach (var action in actionsEl.EnumerateArray())
            {
                var actionPath = $"$.actions[{index}]";
                if (action.ValueKind == JsonValueKind.Object)
                {
                    ValidateAction(
                        action,
                        actionPath,
                        packageId,
                        packagePlatforms,
                        hasRequiredRuntimeVersion,
                        familySpecs,
                        prohibitedCapabilities,
                        maxRegexLen,
                        maxDefaultLen,
                        seenActionIds,
                        errors);
                }

                index++;
            }
        }
    }

    /// <summary>
    /// Validates server version bounds, API version, and platform consistency in <c>compatibility</c>.
    /// </summary>
    /// <param name="compat">The compatibility JSON object.</param>
    /// <param name="packagePlatforms">The platforms declared in <c>package.supportedPlatforms</c>.</param>
    /// <param name="settings">The configured server registry options.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateCompatibility(
        JsonElement compat,
        HashSet<string> packagePlatforms,
        ManifestRegistryOptions settings,
        List<ManifestValidationError> errors)
    {
        var minVerRaw = GetOptionalString(compat, "minServerVersion");
        var maxVerRaw = GetOptionalString(compat, "maxServerVersion");
        var hasMin = SemanticVersion.TryParse(minVerRaw, out var minVer);
        SemanticVersion maxVer = default;
        var hasMax = !string.IsNullOrWhiteSpace(maxVerRaw) && SemanticVersion.TryParse(maxVerRaw, out maxVer);

        if (minVerRaw is not null && !hasMin)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_VERSION",
                "$.compatibility.minServerVersion",
                "compatibility.minServerVersion must be a valid SemVer 2.0.0 string."));
        }

        if (maxVerRaw is not null && !hasMax)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_VERSION",
                "$.compatibility.maxServerVersion",
                "compatibility.maxServerVersion must be a valid SemVer 2.0.0 string."));
        }

        if (hasMin && hasMax && minVer > maxVer)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INCOMPATIBLE_VERSION",
                "$.compatibility",
                "compatibility.minServerVersion must not be greater than compatibility.maxServerVersion."));
        }

        if (SemanticVersion.TryParse(settings.ServerVersion, out var serverVersion))
        {
            if (hasMin && serverVersion < minVer)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INCOMPATIBLE_VERSION",
                    "$.compatibility.minServerVersion",
                    $"Manifest requires server version >= '{minVer.Raw}', but this server is '{serverVersion.Raw}'."));
            }

            if (hasMax && serverVersion > maxVer)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INCOMPATIBLE_VERSION",
                    "$.compatibility.maxServerVersion",
                    $"Manifest supports server version <= '{maxVer.Raw}', but this server is '{serverVersion.Raw}'."));
            }
        }

        var requiredApi = GetOptionalString(compat, "requiredServerApiVersion");
        if (!string.IsNullOrWhiteSpace(requiredApi) &&
            !string.Equals(requiredApi, settings.ServerApiVersion, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INCOMPATIBLE_VERSION",
                "$.compatibility.requiredServerApiVersion",
                $"Manifest requires server API version '{requiredApi}', but this server provides '{settings.ServerApiVersion}'."));
        }

        if (compat.TryGetProperty("supportedPlatforms", out var compatPlats) &&
            compatPlats.ValueKind == JsonValueKind.Array &&
            packagePlatforms.Count > 0)
        {
            foreach (var plat in compatPlats.EnumerateArray())
            {
                var p = plat.GetString();
                if (!string.IsNullOrWhiteSpace(p) && !packagePlatforms.Contains(p))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INCOMPATIBLE_VERSION",
                        "$.compatibility.supportedPlatforms",
                        $"Compatibility platform '{p}' is not declared in package.supportedPlatforms."));
                }
            }
        }
    }

    /// <summary>
    /// Validates deprecation SemVer fields when present.
    /// </summary>
    /// <param name="deprecation">The deprecation JSON object.</param>
    /// <param name="path">The JSON path.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateDeprecation(JsonElement deprecation, string path, List<ManifestValidationError> errors)
    {
        var since = GetOptionalString(deprecation, "deprecatedSinceVersion");
        var removal = GetOptionalString(deprecation, "removalTargetVersion");

        SemanticVersion sinceVer = default;
        SemanticVersion removalVer = default;
        var hasSince = !string.IsNullOrWhiteSpace(since) && SemanticVersion.TryParse(since, out sinceVer);
        var hasRemoval = !string.IsNullOrWhiteSpace(removal) && SemanticVersion.TryParse(removal, out removalVer);

        if (since is not null && !hasSince)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_VERSION",
                $"{path}.deprecatedSinceVersion",
                "deprecatedSinceVersion must conform strictly to SemVer 2.0.0."));
        }

        if (removal is not null && !hasRemoval)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_VERSION",
                $"{path}.removalTargetVersion",
                "removalTargetVersion must conform strictly to SemVer 2.0.0."));
        }

        if (hasSince && hasRemoval && removalVer < sinceVer)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                "removalTargetVersion must not be earlier than deprecatedSinceVersion."));
        }
    }

    /// <summary>
    /// Validates an individual action declaration, including duplicate IDs, package binding, driver rules, capabilities, inputs, and outputs.
    /// </summary>
    private static void ValidateAction(
        JsonElement action,
        string actionPath,
        string? packageId,
        HashSet<string> packagePlatforms,
        bool hasRequiredRuntimeVersion,
        Dictionary<string, JsonElement> familySpecs,
        HashSet<string> prohibitedCapabilities,
        int maxRegexLen,
        int maxDefaultLen,
        HashSet<string> seenActionIds,
        List<ManifestValidationError> errors)
    {
        var actionId = GetOptionalString(action, "id");
        if (!string.IsNullOrWhiteSpace(actionId) && !seenActionIds.Add(actionId))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_DUPLICATE_ACTION_ID",
                $"{actionPath}.id",
                $"Duplicate action identifier '{actionId}' within the same manifest."));
        }

        if (action.TryGetProperty("implementationBinding", out var binding) && binding.ValueKind == JsonValueKind.Object)
        {
            var bindingPkgId = GetOptionalString(binding, "packageId");
            if (packageId is not null && bindingPkgId is not null &&
                !string.Equals(packageId, bindingPkgId, StringComparison.Ordinal))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_PACKAGE_BINDING",
                    $"{actionPath}.implementationBinding.packageId",
                    $"Action implementationBinding.packageId '{bindingPkgId}' must match package.packageId '{packageId}'."));
            }
        }

        var familyId = GetOptionalString(action, "integrationFamily");
        if (!string.IsNullOrWhiteSpace(familyId) && familySpecs.TryGetValue(familyId, out var familySpec))
        {
            ValidateDesktopDriverRequirements(action, actionPath, familySpec, packagePlatforms, hasRequiredRuntimeVersion, errors);
        }

        if (action.TryGetProperty("capabilities", out var caps) && caps.ValueKind == JsonValueKind.Array)
        {
            var capIdx = 0;
            foreach (var cap in caps.EnumerateArray())
            {
                var capName = cap.GetString() ?? string.Empty;
                if (prohibitedCapabilities.Contains(capName))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_PROHIBITED_CAPABILITY",
                        $"{actionPath}.capabilities[{capIdx}]",
                        $"Capability '{capName}' is explicitly prohibited by Server security policy."));
                }

                capIdx++;
            }
        }

        if (action.TryGetProperty("deprecation", out var actionDep) && actionDep.ValueKind == JsonValueKind.Object)
        {
            ValidateDeprecation(actionDep, $"{actionPath}.deprecation", errors);
        }

        if (action.TryGetProperty("inputs", out var inputs) && inputs.ValueKind == JsonValueKind.Array)
        {
            var seenParamNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paramIndex = 0;
            foreach (var param in inputs.EnumerateArray())
            {
                var paramPath = $"{actionPath}.inputs[{paramIndex}]";
                if (param.ValueKind == JsonValueKind.Object)
                {
                    ValidateParameter(param, paramPath, seenParamNames, maxRegexLen, maxDefaultLen, errors);
                }

                paramIndex++;
            }
        }

        if (action.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Array)
        {
            var seenOutputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outputIndex = 0;
            foreach (var output in outputs.EnumerateArray())
            {
                var outputPath = $"{actionPath}.outputs[{outputIndex}]";
                if (output.ValueKind == JsonValueKind.Object)
                {
                    var outName = GetOptionalString(output, "name");
                    if (!string.IsNullOrWhiteSpace(outName) && !seenOutputNames.Add(outName))
                    {
                        errors.Add(new ManifestValidationError(
                            "MANIFEST_INVALID_IDENTIFIER",
                            $"{outputPath}.name",
                            $"Duplicate output name '{outName}' within action '{actionId}'."));
                    }
                }

                outputIndex++;
            }
        }
    }

    /// <summary>
    /// Enforces driver, platform, runtime, and permission consistency for integration families that declare a specific driver (such as Appium desktop families).
    /// </summary>
    private static void ValidateDesktopDriverRequirements(
        JsonElement action,
        string actionPath,
        JsonElement familySpec,
        HashSet<string> packagePlatforms,
        bool hasRequiredRuntimeVersion,
        List<ManifestValidationError> errors)
    {
        if (!familySpec.TryGetProperty("driver", out var expectedDriverEl) ||
            expectedDriverEl.ValueKind != JsonValueKind.String)
        {
            return;
        }

        var expectedDriver = expectedDriverEl.GetString()!;
        var expectedFramework = GetOptionalString(familySpec, "framework") ?? string.Empty;
        var allowedHostPlatforms = GetStringArray(familySpec, "allowedHostPlatforms");
        var requiredPermissions = GetStringArray(familySpec, "requiredPermissions");

        if (allowedHostPlatforms.Count > 0 &&
            (packagePlatforms.Count == 0 || packagePlatforms.Any(p => !allowedHostPlatforms.Contains(p, StringComparer.Ordinal))))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INCOMPATIBLE_VERSION",
                "$.package.supportedPlatforms",
                $"Integration family requires host platforms within [{string.Join(", ", allowedHostPlatforms)}]."));
        }

        if (!hasRequiredRuntimeVersion)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_MISSING_REQUIRED_FIELD",
                "$.package.requiredRuntimeVersion",
                "Driver-backed desktop integration families require 'package.requiredRuntimeVersion'."));
        }

        if (!action.TryGetProperty("driverRequirements", out var driverReq) || driverReq.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_MISSING_REQUIRED_FIELD",
                $"{actionPath}.driverRequirements",
                $"Integration family requires 'driverRequirements' specifying driver '{expectedDriver}'."));
            return;
        }

        var declaredFramework = GetOptionalString(driverReq, "framework");
        var declaredDriver = GetOptionalString(driverReq, "driver");
        var declaredPerms = GetStringArray(driverReq, "requiredPermissions");

        if (!string.Equals(declaredFramework, expectedFramework, StringComparison.Ordinal) ||
            !string.Equals(declaredDriver, expectedDriver, StringComparison.Ordinal))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_PACKAGE_BINDING",
                $"{actionPath}.driverRequirements",
                $"Expected framework '{expectedFramework}' and driver '{expectedDriver}'."));
        }

        foreach (var reqPerm in requiredPermissions)
        {
            if (!declaredPerms.Contains(reqPerm, StringComparer.Ordinal))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_MISSING_REQUIRED_FIELD",
                    $"{actionPath}.driverRequirements.requiredPermissions",
                    $"Missing required host permission '{reqPerm}'."));
            }
        }
    }

    /// <summary>
    /// Validates parameter name uniqueness, numeric/string constraints, defaultValue compatibility, and ReDoS regex safety.
    /// </summary>
    private static void ValidateParameter(
        JsonElement param,
        string paramPath,
        HashSet<string> seenParamNames,
        int maxRegexLen,
        int maxDefaultLen,
        List<ManifestValidationError> errors)
    {
        var name = GetOptionalString(param, "name");
        if (!string.IsNullOrWhiteSpace(name) && !seenParamNames.Add(name))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_IDENTIFIER",
                $"{paramPath}.name",
                $"Duplicate parameter name '{name}'."));
        }

        var paramType = GetOptionalString(param, "type") ?? string.Empty;

        // Numeric constraints consistency.
        double? min = null, max = null, exMin = null, exMax = null, multipleOf = null;
        if (param.TryGetProperty("numericConstraints", out var numConstraints) && numConstraints.ValueKind == JsonValueKind.Object)
        {
            if (paramType is not ("integer" or "number"))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.numericConstraints",
                    $"numericConstraints can only be declared on 'integer' or 'number' parameters, not '{paramType}'."));
            }

            min = GetOptionalDouble(numConstraints, "minimum");
            max = GetOptionalDouble(numConstraints, "maximum");
            exMin = GetOptionalDouble(numConstraints, "exclusiveMinimum");
            exMax = GetOptionalDouble(numConstraints, "exclusiveMaximum");
            multipleOf = GetOptionalDouble(numConstraints, "multipleOf");

            if (min.HasValue && max.HasValue && min.Value > max.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.numericConstraints",
                    "numericConstraints.minimum must not exceed numericConstraints.maximum."));
            }

            if (exMin.HasValue && exMax.HasValue && exMin.Value >= exMax.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.numericConstraints",
                    "numericConstraints.exclusiveMinimum must be strictly less than numericConstraints.exclusiveMaximum."));
            }

            if (min.HasValue && exMax.HasValue && min.Value >= exMax.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.numericConstraints",
                    "numericConstraints.minimum must be strictly less than numericConstraints.exclusiveMaximum."));
            }

            if (exMin.HasValue && max.HasValue && exMin.Value >= max.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.numericConstraints",
                    "numericConstraints.exclusiveMinimum must be strictly less than numericConstraints.maximum."));
            }
        }

        // String constraints & ReDoS safety.
        int? minLen = null, maxLen = null;
        string? format = null, prefix = null, suffix = null, regex = null;
        if (param.TryGetProperty("stringConstraints", out var strConstraints) && strConstraints.ValueKind == JsonValueKind.Object)
        {
            if (paramType is not ("string" or "uri" or "duration"))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.stringConstraints",
                    $"stringConstraints can only be declared on string-based parameters, not '{paramType}'."));
            }

            minLen = GetOptionalInt(strConstraints, "minLength");
            maxLen = GetOptionalInt(strConstraints, "maxLength");
            format = GetOptionalString(strConstraints, "format");
            prefix = GetOptionalString(strConstraints, "prefix");
            suffix = GetOptionalString(strConstraints, "suffix");
            regex = GetOptionalString(strConstraints, "regex");

            if (minLen.HasValue && maxLen.HasValue && minLen.Value > maxLen.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.stringConstraints",
                    "stringConstraints.minLength must not exceed stringConstraints.maxLength."));
            }

            if (maxLen.HasValue && prefix is not null && suffix is not null && prefix.Length + suffix.Length > maxLen.Value)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.stringConstraints",
                    "Combined prefix and suffix lengths exceed stringConstraints.maxLength."));
            }

            if (regex is not null && !SafeRegexValidator.TryValidatePattern(regex, maxRegexLen, out var regexError))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_UNSAFE_REGEX",
                    $"{paramPath}.stringConstraints.regex",
                    regexError ?? "Regular expression failed ReDoS safety validation."));
            }
        }

        // AllowedValues type checks.
        List<JsonElement>? allowedValues = null;
        if (param.TryGetProperty("allowedValues", out var allowedEl) && allowedEl.ValueKind == JsonValueKind.Array)
        {
            allowedValues = [];
            var avIdx = 0;
            foreach (var item in allowedEl.EnumerateArray())
            {
                allowedValues.Add(item);
                if (!MatchesParameterType(item, paramType))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INVALID_CONSTRAINT",
                        $"{paramPath}.allowedValues[{avIdx}]",
                        $"Allowed value at index {avIdx} does not match parameter type '{paramType}'."));
                }

                avIdx++;
            }
        }

        // DefaultValue type, length, allowedValues, and constraint checks.
        if (param.TryGetProperty("defaultValue", out var defaultEl) && defaultEl.ValueKind != JsonValueKind.Null)
        {
            if (defaultEl.GetRawText().Length > maxDefaultLen)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_LIMIT_EXCEEDED",
                    $"{paramPath}.defaultValue",
                    $"defaultValue exceeds maximum length of {maxDefaultLen} characters."));
            }

            if (!MatchesParameterType(defaultEl, paramType))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    $"{paramPath}.defaultValue",
                    $"defaultValue does not match declared parameter type '{paramType}'."));
            }
            else
            {
                if (allowedValues is not null && !allowedValues.Any(av => Draft202012SchemaEvaluator.JsonElementsEqual(av, defaultEl)))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INVALID_CONSTRAINT",
                        $"{paramPath}.defaultValue",
                        "defaultValue must be included in allowedValues."));
                }

                if (defaultEl.ValueKind == JsonValueKind.Number && defaultEl.TryGetDouble(out var defNum))
                {
                    if ((min.HasValue && defNum < min.Value) ||
                        (max.HasValue && defNum > max.Value) ||
                        (exMin.HasValue && defNum <= exMin.Value) ||
                        (exMax.HasValue && defNum >= exMax.Value) ||
                        (multipleOf.HasValue && multipleOf.Value > 0 && Math.Abs(defNum / multipleOf.Value - Math.Round(defNum / multipleOf.Value)) > 1e-9))
                    {
                        errors.Add(new ManifestValidationError(
                            "MANIFEST_INVALID_CONSTRAINT",
                            $"{paramPath}.defaultValue",
                            "defaultValue violates numericConstraints."));
                    }
                }

                if (defaultEl.ValueKind == JsonValueKind.String)
                {
                    var defStr = defaultEl.GetString() ?? string.Empty;
                    if ((minLen.HasValue && defStr.Length < minLen.Value) ||
                        (maxLen.HasValue && defStr.Length > maxLen.Value) ||
                        (prefix is not null && !defStr.StartsWith(prefix, StringComparison.Ordinal)) ||
                        (suffix is not null && !defStr.EndsWith(suffix, StringComparison.Ordinal)) ||
                        (format is not null && !Draft202012SchemaEvaluator.ValidateFormat(defStr, format)))
                    {
                        errors.Add(new ManifestValidationError(
                            "MANIFEST_INVALID_CONSTRAINT",
                            $"{paramPath}.defaultValue",
                            "defaultValue violates stringConstraints."));
                    }
                    else if (regex is not null &&
                             SafeRegexValidator.TryIsMatch(regex, defStr, maxRegexLen, out var matched, out _) &&
                             !matched)
                    {
                        errors.Add(new ManifestValidationError(
                            "MANIFEST_INVALID_CONSTRAINT",
                            $"{paramPath}.defaultValue",
                            "defaultValue does not match stringConstraints.regex."));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Checks whether a JSON literal matches a custom action parameter type declaration.
    /// </summary>
    /// <param name="value">The JSON value element.</param>
    /// <param name="paramType">The declared parameter type.</param>
    /// <returns><see langword="true"/> when compatible.</returns>
    private static bool MatchesParameterType(JsonElement value, string paramType)
    {
        return paramType switch
        {
            "string" or "duration" => value.ValueKind == JsonValueKind.String,
            "uri" => value.ValueKind == JsonValueKind.String &&
                     Draft202012SchemaEvaluator.ValidateFormat(value.GetString() ?? string.Empty, "uri"),
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "number" => value.ValueKind == JsonValueKind.Number,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "array" => value.ValueKind == JsonValueKind.Array,
            "object" => value.ValueKind == JsonValueKind.Object,
            _ => false
        };
    }

    /// <summary>
    /// Parses a validated manifest JSON root element into a strongly typed <see cref="ParsedManifestDocument"/>.
    /// </summary>
    /// <param name="root">The validated JSON root element.</param>
    /// <param name="rawJson">The original raw JSON document.</param>
    /// <returns>The parsed manifest document.</returns>
    private static ParsedManifestDocument ParseValidatedDocument(JsonElement root, string rawJson)
    {
        var pkg = root.GetProperty("package");
        var integrity = pkg.GetProperty("integrity");
        var entrypoint = pkg.GetProperty("entrypoint");

        var package = new ManifestPackageMetadata(
            PackageId: pkg.GetProperty("packageId").GetString()!,
            Version: pkg.GetProperty("version").GetString()!,
            DistributionType: pkg.GetProperty("distributionType").GetString()!,
            Runtime: pkg.GetProperty("runtime").GetString()!,
            ImplementationLanguage: GetOptionalString(pkg, "implementationLanguage"),
            ExecutionTarget: pkg.GetProperty("executionTarget").GetString()!,
            SupportedPlatforms: GetStringArray(pkg, "supportedPlatforms"),
            RequiredRuntimeVersion: GetOptionalString(pkg, "requiredRuntimeVersion"),
            SourceUrl: GetOptionalString(pkg, "sourceUrl"),
            Sha256: integrity.GetProperty("sha256").GetString()!,
            PublisherSignature: GetOptionalString(integrity, "publisherSignature"),
            EntrypointKind: entrypoint.GetProperty("kind").GetString()!,
            EntrypointTarget: entrypoint.GetProperty("target").GetString()!,
            ToolCommand: GetOptionalString(entrypoint, "toolCommand"),
            RequiresUserApprovalToInstall: !entrypoint.TryGetProperty("requiresUserApprovalToInstall", out var reqApproval) ||
                                           reqApproval.GetBoolean());

        var compat = root.GetProperty("compatibility");
        var compatibility = new ManifestCompatibilityMetadata(
            MinServerVersion: compat.GetProperty("minServerVersion").GetString()!,
            MaxServerVersion: GetOptionalString(compat, "maxServerVersion"),
            RequiredServerApiVersion: GetOptionalString(compat, "requiredServerApiVersion"),
            SupportedPlatforms: GetStringArray(compat, "supportedPlatforms"));

        var dependencies = new List<ManifestDependencyMetadata>();
        if (root.TryGetProperty("dependencies", out var depsEl) && depsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var dep in depsEl.EnumerateArray())
            {
                dependencies.Add(new ManifestDependencyMetadata(
                    dep.GetProperty("id").GetString()!,
                    dep.GetProperty("versionRange").GetString()!,
                    dep.GetProperty("required").GetBoolean()));
            }
        }

        var actions = new List<ManifestActionDescriptor>();
        foreach (var action in root.GetProperty("actions").EnumerateArray())
        {
            var binding = action.GetProperty("implementationBinding");
            var inputs = new List<ManifestActionParameter>();
            foreach (var param in action.GetProperty("inputs").EnumerateArray())
            {
                ManifestNumericConstraints? numericConstraints = null;
                if (param.TryGetProperty("numericConstraints", out var nc) && nc.ValueKind == JsonValueKind.Object)
                {
                    numericConstraints = new ManifestNumericConstraints(
                        GetOptionalDouble(nc, "minimum"),
                        GetOptionalDouble(nc, "maximum"),
                        GetOptionalDouble(nc, "exclusiveMinimum"),
                        GetOptionalDouble(nc, "exclusiveMaximum"),
                        GetOptionalDouble(nc, "multipleOf"));
                }

                ManifestStringConstraints? stringConstraints = null;
                if (param.TryGetProperty("stringConstraints", out var sc) && sc.ValueKind == JsonValueKind.Object)
                {
                    stringConstraints = new ManifestStringConstraints(
                        GetOptionalInt(sc, "minLength"),
                        GetOptionalInt(sc, "maxLength"),
                        GetOptionalString(sc, "format"),
                        GetOptionalString(sc, "prefix"),
                        GetOptionalString(sc, "suffix"),
                        GetOptionalString(sc, "regex"));
                }

                var allowedValuesJson = new List<string>();
                if (param.TryGetProperty("allowedValues", out var av) && av.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in av.EnumerateArray())
                    {
                        allowedValuesJson.Add(item.GetRawText());
                    }
                }

                inputs.Add(new ManifestActionParameter(
                    Name: param.GetProperty("name").GetString()!,
                    Type: param.GetProperty("type").GetString()!,
                    Required: param.GetProperty("required").GetBoolean(),
                    Description: param.GetProperty("description").GetString()!,
                    DefaultValueJson: param.TryGetProperty("defaultValue", out var dv) ? dv.GetRawText() : null,
                    AllowedValuesJson: allowedValuesJson,
                    NumericConstraints: numericConstraints,
                    StringConstraints: stringConstraints,
                    Sensitive: param.TryGetProperty("sensitive", out var sens) && sens.GetBoolean()));
            }

            var outputs = new List<ManifestActionOutput>();
            foreach (var output in action.GetProperty("outputs").EnumerateArray())
            {
                outputs.Add(new ManifestActionOutput(
                    Name: output.GetProperty("name").GetString()!,
                    Type: output.GetProperty("type").GetString()!,
                    Description: output.GetProperty("description").GetString()!,
                    Nullable: output.TryGetProperty("nullable", out var nul) && nul.GetBoolean()));
            }

            string? driverFramework = null, driverName = null, automationBackend = null;
            IReadOnlyList<string> requiredPermissions = [];
            if (action.TryGetProperty("driverRequirements", out var dr) && dr.ValueKind == JsonValueKind.Object)
            {
                driverFramework = GetOptionalString(dr, "framework");
                driverName = GetOptionalString(dr, "driver");
                automationBackend = GetOptionalString(dr, "automationBackend");
                requiredPermissions = GetStringArray(dr, "requiredPermissions");
            }

            actions.Add(new ManifestActionDescriptor(
                Id: action.GetProperty("id").GetString()!,
                DisplayName: action.GetProperty("displayName").GetString()!,
                Description: action.GetProperty("description").GetString()!,
                Category: action.GetProperty("category").GetString()!,
                IntegrationFamily: action.GetProperty("integrationFamily").GetString()!,
                ExecutionTarget: action.GetProperty("executionTarget").GetString()!,
                ImplementationPackageId: binding.GetProperty("packageId").GetString()!,
                ImplementationHandler: binding.GetProperty("handler").GetString()!,
                Inputs: inputs,
                Outputs: outputs,
                Capabilities: GetStringArray(action, "capabilities"),
                Deprecation: ParseDeprecation(action),
                DriverFramework: driverFramework,
                DriverName: driverName,
                AutomationBackend: automationBackend,
                RequiredPermissions: requiredPermissions));
        }

        return new ParsedManifestDocument(
            Format: root.GetProperty("format").GetString()!,
            SchemaVersion: root.GetProperty("schemaVersion").GetString()!,
            ManifestId: root.GetProperty("manifestId").GetString()!,
            Version: root.GetProperty("version").GetString()!,
            DisplayName: root.GetProperty("displayName").GetString()!,
            Description: root.GetProperty("description").GetString()!,
            Publisher: root.GetProperty("publisher").GetString()!,
            License: GetOptionalString(root, "license"),
            HomepageUrl: GetOptionalString(root, "homepageUrl"),
            Package: package,
            Compatibility: compatibility,
            Dependencies: dependencies,
            Actions: actions,
            Deprecation: ParseDeprecation(root),
            RawManifestJson: rawJson);
    }

    /// <summary>
    /// Parses an optional <c>deprecation</c> object from a JSON element.
    /// </summary>
    /// <param name="parent">The parent JSON element.</param>
    /// <returns>The parsed deprecation metadata, or <see langword="null"/> if absent.</returns>
    private static ManifestDeprecationMetadata? ParseDeprecation(JsonElement parent)
    {
        if (!parent.TryGetProperty("deprecation", out var dep) || dep.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new ManifestDeprecationMetadata(
            IsDeprecated: dep.GetProperty("isDeprecated").GetBoolean(),
            DeprecatedSinceVersion: GetOptionalString(dep, "deprecatedSinceVersion"),
            ReplacementActionId: GetOptionalString(dep, "replacementActionId"),
            RemovalTargetVersion: GetOptionalString(dep, "removalTargetVersion"),
            Message: GetOptionalString(dep, "message"));
    }

    /// <summary>
    /// Reads an optional string property from a JSON object.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The string value or <see langword="null"/>.</returns>
    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    /// <summary>
    /// Reads an optional integer property from a JSON object.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The integer value or <see langword="null"/>.</returns>
    private static int? GetOptionalInt(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.TryGetInt32(out var val)
            ? val
            : null;
    }

    /// <summary>
    /// Reads an optional double property from a JSON object.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The double value or <see langword="null"/>.</returns>
    private static double? GetOptionalDouble(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.TryGetDouble(out var val)
            ? val
            : null;
    }

    /// <summary>
    /// Reads a string array property from a JSON object.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The read-only list of strings.</returns>
    private static IReadOnlyList<string> GetStringArray(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<string>(prop.GetArrayLength());
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                list.Add(item.GetString()!);
            }
        }

        return list;
    }
}
