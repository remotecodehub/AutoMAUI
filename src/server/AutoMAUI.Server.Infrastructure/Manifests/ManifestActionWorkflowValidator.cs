using System.Globalization;
using System.Text.Json;
using System.Xml;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Validates workflow steps against built-in Elsa activities and registered custom action manifests,
/// enforcing manifest lifecycle status, version compatibility, parameter contracts, deprecation, and execution policy gates.
/// </summary>
/// <param name="activityCatalog">The built-in server activity catalog.</param>
/// <param name="manifestRepository">The custom action manifest registry repository.</param>
/// <param name="ownerContext">The current ownership scope context.</param>
/// <param name="executionPolicy">The policy enforcing implementation, adapter, and authorization gates.</param>
internal sealed class ManifestActionWorkflowValidator(
    IActivityCatalog activityCatalog,
    IManifestRegistryRepository manifestRepository,
    IManifestOwnerContext ownerContext,
    ICustomActionExecutionPolicy executionPolicy) : IManifestActionWorkflowValidator
{
    /// <summary>
    /// Built-in non-executable MCP action identifiers declared in the public root manifest.
    /// </summary>
    private static readonly HashSet<string> BuiltInUnimplementedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mcp.http",
        "mcp.stdio"
    };

    /// <summary>
    /// Capabilities strictly prohibited by Server execution policy.
    /// </summary>
    private static readonly HashSet<string> ProhibitedCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "arbitrary-code-execution",
        "unrestricted-shell",
        "unrestricted-filesystem",
        "unrestricted-network",
        "direct-database-access"
    };

    /// <summary>
    /// Meta-parameters permitted on workflow steps referencing manifest-backed custom actions.
    /// </summary>
    private static readonly HashSet<string> ReservedMetaParameters = new(StringComparer.Ordinal)
    {
        "manifestId",
        "manifestVersion",
        "outputKey"
    };

    /// <summary>
    /// Validates workflow steps against built-in activities and registered custom action manifests.
    /// </summary>
    /// <param name="steps">The workflow steps to validate.</param>
    /// <param name="requireExecutionReadiness">Whether to enforce package installation, execution adapter, and server policy gates.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any violations.</returns>
    public async Task<WorkflowValidationResult> ValidateStepsAsync(
        IReadOnlyList<WorkflowStep> steps,
        bool requireExecutionReadiness,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var errors = new List<WorkflowValidationError>();
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());

        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var prefix = $"steps[{index}]";

            // 1. Built-in Elsa activity catalog takes precedence.
            var builtInEntry = activityCatalog.Find(step.ActivityType);
            if (builtInEntry is not null)
            {
                var builtInResult = activityCatalog.ValidateStepsForExecution([step]);
                if (!builtInResult.IsValid)
                {
                    foreach (var err in builtInResult.Errors)
                    {
                        var remappedField = err.Field.StartsWith("steps[0]", StringComparison.Ordinal)
                            ? string.Concat(prefix, err.Field["steps[0]".Length..])
                            : err.Field;
                        errors.Add(new WorkflowValidationError(err.Code, remappedField, err.Message));
                    }
                }

                continue;
            }

            // 2. Built-in manifest-declared actions that do not yet have authorized adapters (e.g. mcp.http, mcp.stdio).
            if (BuiltInUnimplementedActions.Contains(step.ActivityType))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.not_implemented",
                    $"{prefix}.activityType",
                    $"Built-in action '{step.ActivityType}' is declared in the public manifest but its authorized runtime adapter is not yet implemented."));
                continue;
            }

            // 3. Resolve custom action from manifest registry within owner scope.
            var requestedVersion = step.Parameters.TryGetValue("manifestVersion", out var mv) && !string.IsNullOrWhiteSpace(mv)
                ? mv.Trim()
                : null;

            var lookup = await manifestRepository.FindActionAsync(
                step.ActivityType,
                requestedVersion,
                ownerScope,
                cancellationToken);

            if (lookup is null)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.action.not_found",
                    $"{prefix}.activityType",
                    $"Action '{step.ActivityType}' is neither a built-in activity nor registered in any custom action manifest."));
                continue;
            }

            if (step.Parameters.TryGetValue("manifestId", out var requestedManifestId) &&
                !string.IsNullOrWhiteSpace(requestedManifestId))
            {
                var normalizedRequested = CustomActionManifestRegistration.NormalizeManifestId(requestedManifestId);
                if (!string.Equals(normalizedRequested, lookup.Registration.ManifestId, StringComparison.Ordinal))
                {
                    errors.Add(new WorkflowValidationError(
                        "workflow.manifest.mismatch",
                        $"{prefix}.parameters.manifestId",
                        $"Action '{step.ActivityType}' belongs to manifest '{lookup.Registration.ManifestId}', not '{normalizedRequested}'."));
                    continue;
                }
            }

            if (lookup.Registration.Status != ManifestLifecycleStatus.Active)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.manifest.inactive",
                    $"{prefix}.activityType",
                    $"Manifest '{lookup.Registration.ManifestId}' for action '{step.ActivityType}' is '{lookup.Registration.Status}' and cannot be used."));
                continue;
            }

            if (requestedVersion is not null &&
                !string.Equals(lookup.Version.Version, requestedVersion, StringComparison.Ordinal))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.manifest.version_unsupported",
                    $"{prefix}.parameters.manifestVersion",
                    $"Requested manifest version '{requestedVersion}' was not found for action '{step.ActivityType}' in manifest '{lookup.Registration.ManifestId}'."));
                continue;
            }

            if ((lookup.Version.Deprecation?.IsDeprecated ?? false) ||
                (lookup.Action.Deprecation?.IsDeprecated ?? false))
            {
                var replacement = lookup.Action.Deprecation?.ReplacementActionId ?? lookup.Version.Deprecation?.ReplacementActionId;
                var replacementHint = string.IsNullOrWhiteSpace(replacement)
                    ? string.Empty
                    : $" Recommended replacement: '{replacement}'.";
                errors.Add(new WorkflowValidationError(
                    "workflow.action.deprecated",
                    $"{prefix}.activityType",
                    $"Action '{step.ActivityType}' in manifest '{lookup.Registration.ManifestId}@{lookup.Version.Version}' is deprecated.{replacementHint}"));
                continue;
            }

            var prohibitedCap = lookup.Action.Capabilities.FirstOrDefault(cap => ProhibitedCapabilities.Contains(cap));
            if (prohibitedCap is not null)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.action.capability_prohibited",
                    $"{prefix}.activityType",
                    $"Action '{step.ActivityType}' declares prohibited capability '{prohibitedCap}'."));
                continue;
            }

            ValidateCustomActionParameters(lookup.Action, step, prefix, errors);

            if (requireExecutionReadiness)
            {
                var readiness = executionPolicy.Evaluate(lookup.Registration, lookup.Version, lookup.Action);
                if (!readiness.CanExecute)
                {
                    errors.Add(new WorkflowValidationError(
                        readiness.BlockingCode ?? "workflow.action.adapter_missing",
                        $"{prefix}.activityType",
                        readiness.BlockingReason ?? $"Action '{step.ActivityType}' is not authorized or ready for execution."));
                }
            }
        }

        return errors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(errors);
    }

    /// <summary>
    /// Validates workflow step parameters against a custom action's declared <see cref="ManifestActionParameter"/> contracts.
    /// </summary>
    /// <param name="action">The custom action descriptor.</param>
    /// <param name="step">The workflow step.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateCustomActionParameters(
        ManifestActionDescriptor action,
        WorkflowStep step,
        string prefix,
        List<WorkflowValidationError> errors)
    {
        var declaredByName = action.Inputs.ToDictionary(static p => p.Name, StringComparer.Ordinal);

        foreach (var key in step.Parameters.Keys)
        {
            if (!declaredByName.ContainsKey(key) && !ReservedMetaParameters.Contains(key))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.unsupported",
                    $"{prefix}.parameters.{key}",
                    $"Parameter '{key}' is not declared by custom action '{action.Id}'."));
            }
        }

        foreach (var param in action.Inputs)
        {
            var hasValue = step.Parameters.TryGetValue(param.Name, out var rawValue) && !string.IsNullOrWhiteSpace(rawValue);
            if (!hasValue)
            {
                if (param.Required && string.IsNullOrWhiteSpace(param.DefaultValueJson))
                {
                    errors.Add(new WorkflowValidationError(
                        "workflow.activity.parameter.required",
                        $"{prefix}.parameters.{param.Name}",
                        $"Custom action '{action.Id}' requires parameter '{param.Name}'."));
                }

                continue;
            }

            ValidateParameterValue(param, rawValue!, $"{prefix}.parameters.{param.Name}", errors);
        }
    }

    /// <summary>
    /// Validates a single step parameter string value against type, allowed values, numeric constraints, and string constraints.
    /// </summary>
    /// <param name="param">The parameter contract.</param>
    /// <param name="rawValue">The raw step parameter string value.</param>
    /// <param name="field">The diagnostic field path.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateParameterValue(
        ManifestActionParameter param,
        string rawValue,
        string field,
        List<WorkflowValidationError> errors)
    {
        var trimmed = rawValue.Trim();

        switch (param.Type)
        {
            case "integer":
                if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be an integer."));
                    return;
                }

                ValidateNumericConstraints(param, intVal, field, errors);
                ValidateAllowedValues(param, intVal.ToString(CultureInfo.InvariantCulture), field, errors);
                break;

            case "number":
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var numVal) ||
                    double.IsNaN(numVal) || double.IsInfinity(numVal))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a valid number."));
                    return;
                }

                ValidateNumericConstraints(param, numVal, field, errors);
                ValidateAllowedValues(param, trimmed, field, errors);
                break;

            case "boolean":
                if (!bool.TryParse(trimmed, out var boolVal))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be 'true' or 'false'."));
                    return;
                }

                ValidateAllowedValues(param, boolVal ? "true" : "false", field, errors);
                break;

            case "array":
                if (!IsValidJsonKind(trimmed, JsonValueKind.Array))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a valid JSON array."));
                }
                break;

            case "object":
                if (!IsValidJsonKind(trimmed, JsonValueKind.Object))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a valid JSON object."));
                }
                break;

            case "uri":
                if (!Draft202012SchemaEvaluator.ValidateFormat(trimmed, "uri"))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a valid HTTP/HTTPS URI."));
                    return;
                }

                ValidateStringConstraints(param, trimmed, field, errors);
                ValidateAllowedValues(param, JsonSerializer.Serialize(trimmed), field, errors);
                break;

            case "duration":
                if (!TryParseDuration(trimmed))
                {
                    errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a valid ISO-8601 or TimeSpan duration."));
                    return;
                }

                ValidateStringConstraints(param, trimmed, field, errors);
                ValidateAllowedValues(param, JsonSerializer.Serialize(trimmed), field, errors);
                break;

            default:
                ValidateStringConstraints(param, rawValue, field, errors);
                ValidateAllowedValues(param, JsonSerializer.Serialize(rawValue), field, errors);
                break;
        }
    }

    /// <summary>
    /// Validates numeric bounds declared on a parameter.
    /// </summary>
    private static void ValidateNumericConstraints(
        ManifestActionParameter param,
        double value,
        string field,
        List<WorkflowValidationError> errors)
    {
        var nc = param.NumericConstraints;
        if (nc is null)
        {
            return;
        }

        if (nc.Minimum.HasValue && value < nc.Minimum.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be >= {nc.Minimum.Value}."));
        }

        if (nc.Maximum.HasValue && value > nc.Maximum.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be <= {nc.Maximum.Value}."));
        }

        if (nc.ExclusiveMinimum.HasValue && value <= nc.ExclusiveMinimum.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be > {nc.ExclusiveMinimum.Value}."));
        }

        if (nc.ExclusiveMaximum.HasValue && value >= nc.ExclusiveMaximum.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be < {nc.ExclusiveMaximum.Value}."));
        }

        if (nc.MultipleOf.HasValue && nc.MultipleOf.Value > 0)
        {
            var quotient = value / nc.MultipleOf.Value;
            if (Math.Abs(quotient - Math.Round(quotient)) > 1e-9)
            {
                errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be a multiple of {nc.MultipleOf.Value}."));
            }
        }
    }

    /// <summary>
    /// Validates string length, format, prefix, suffix, and safe non-backtracking regex constraints.
    /// </summary>
    private static void ValidateStringConstraints(
        ManifestActionParameter param,
        string value,
        string field,
        List<WorkflowValidationError> errors)
    {
        var sc = param.StringConstraints;
        if (sc is null)
        {
            return;
        }

        if (sc.MinLength.HasValue && value.Length < sc.MinLength.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must be at least {sc.MinLength.Value} characters."));
        }

        if (sc.MaxLength.HasValue && value.Length > sc.MaxLength.Value)
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must not exceed {sc.MaxLength.Value} characters."));
        }

        if (sc.Prefix is not null && !value.StartsWith(sc.Prefix, StringComparison.Ordinal))
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must start with '{sc.Prefix}'."));
        }

        if (sc.Suffix is not null && !value.EndsWith(sc.Suffix, StringComparison.Ordinal))
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must end with '{sc.Suffix}'."));
        }

        if (sc.Format is not null && !Draft202012SchemaEvaluator.ValidateFormat(value, sc.Format))
        {
            errors.Add(new WorkflowValidationError("workflow.activity.parameter.invalid", field, $"Parameter '{param.Name}' must match format '{sc.Format}'."));
        }

        if (sc.Regex is not null)
        {
            if (!SafeRegexValidator.TryIsMatch(sc.Regex, value, 256, out var isMatch, out var failure) || !isMatch)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.invalid",
                    field,
                    failure ?? $"Parameter '{param.Name}' does not match the required pattern."));
            }
        }
    }

    /// <summary>
    /// Validates that a serialized JSON value is present in <see cref="ManifestActionParameter.AllowedValuesJson"/> when declared.
    /// </summary>
    private static void ValidateAllowedValues(
        ManifestActionParameter param,
        string serializedJsonValue,
        string field,
        List<WorkflowValidationError> errors)
    {
        if (param.AllowedValuesJson.Count == 0)
        {
            return;
        }

        using var candidateDoc = JsonDocument.Parse(serializedJsonValue);
        var matched = false;
        foreach (var allowedJson in param.AllowedValuesJson)
        {
            using var allowedDoc = JsonDocument.Parse(allowedJson);
            if (Draft202012SchemaEvaluator.JsonElementsEqual(candidateDoc.RootElement, allowedDoc.RootElement))
            {
                matched = true;
                break;
            }
        }

        if (!matched)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.activity.parameter.invalid",
                field,
                $"Parameter '{param.Name}' is not in the allowed values list."));
        }
    }

    /// <summary>
    /// Checks whether a string parses as a JSON value of the expected <see cref="JsonValueKind"/>.
    /// </summary>
    private static bool IsValidJsonKind(string json, JsonValueKind expectedKind)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            return doc.RootElement.ValueKind == expectedKind;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Checks whether a string is a valid ISO-8601 duration or .NET TimeSpan string.
    /// </summary>
    private static bool TryParseDuration(string value)
    {
        if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out _))
        {
            return true;
        }

        try
        {
            _ = XmlConvert.ToTimeSpan(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
