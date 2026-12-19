using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Provides the canonical activity catalog distinguishing executable, planned, and unknown activities with parameter validation.
/// </summary>
/// <param name="httpOptions">Configured HTTP activity security and resource options.</param>
/// <param name="delayOptions">Configured delay activity duration bounds.</param>
/// <param name="destinationPolicy">HTTP destination and header security policy.</param>
internal sealed partial class DefaultActivityCatalog(
    IOptions<HttpActivityOptions> httpOptions,
    IOptions<DelayActivityOptions> delayOptions,
    HttpDestinationPolicy destinationPolicy) : IActivityCatalog
{
    /// <summary>
    /// Supported HTTP methods for the <c>http.request</c> activity.
    /// </summary>
    private static readonly HashSet<string> SupportedHttpMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "POST",
        "PUT",
        "PATCH",
        "DELETE",
        "HEAD"
    };

    /// <summary>
    /// Supported declarative operations for the <c>data.transform</c> activity.
    /// </summary>
    private static readonly HashSet<string> SupportedTransformOperations = new(StringComparer.OrdinalIgnoreCase)
    {
        "concat",
        "format",
        "uppercase",
        "lowercase",
        "trim",
        "add",
        "subtract",
        "multiply",
        "divide",
        "json.select"
    };

    /// <summary>
    /// Built-in catalog entries keyed by case-insensitive activity type identifier.
    /// </summary>
    private static readonly Dictionary<string, ActivityCatalogEntry> Entries = CreateEntries();

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultActivityCatalog"/> class with default security options.
    /// </summary>
    public DefaultActivityCatalog()
        : this(
            Options.Create(new HttpActivityOptions()),
            Options.Create(new DelayActivityOptions()),
            new HttpDestinationPolicy(
                Options.Create(new HttpActivityOptions()),
                new SystemHostAddressResolver()))
    {
    }

    /// <summary>
    /// Returns all entries currently registered in the activity catalog.
    /// </summary>
    /// <returns>A read-only list of catalog entries.</returns>
    public IReadOnlyList<ActivityCatalogEntry> GetAll() => Entries.Values.ToArray();

    /// <summary>
    /// Looks up a catalog entry by its canonical activity identifier.
    /// </summary>
    /// <param name="activityType">The activity type identifier to search for.</param>
    /// <returns>The matching <see cref="ActivityCatalogEntry"/>, or <see langword="null"/> if unrecognized.</returns>
    public ActivityCatalogEntry? Find(string activityType)
    {
        if (string.IsNullOrWhiteSpace(activityType))
        {
            return null;
        }

        return Entries.GetValueOrDefault(activityType.Trim());
    }

    /// <summary>
    /// Validates that every step references an executable catalog activity with valid required, allowed, and policy-compliant arguments.
    /// </summary>
    /// <param name="steps">The workflow steps to validate for runtime execution.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any execution-readiness violations.</returns>
    public WorkflowValidationResult ValidateStepsForExecution(IReadOnlyList<WorkflowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var errors = new List<WorkflowValidationError>();

        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var prefix = $"steps[{index}]";
            var entry = Find(step.ActivityType);

            if (entry is null)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.unsupported",
                    $"{prefix}.activityType",
                    $"Activity type '{step.ActivityType}' is not recognized by the server activity catalog."));
                continue;
            }

            if (entry.SupportStatus != ActivitySupportStatus.Executable)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.not_implemented",
                    $"{prefix}.activityType",
                    $"Activity type '{step.ActivityType}' is recognized but not yet implemented for execution."));
                continue;
            }

            ValidateStepArguments(entry, step, prefix, errors);
        }

        return errors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(errors);
    }

    /// <summary>
    /// Validates required, allowed, and activity-specific parameter rules for a single executable step.
    /// </summary>
    /// <param name="entry">The catalog entry describing the activity contract.</param>
    /// <param name="step">The step under validation.</param>
    /// <param name="prefix">The field path prefix for error reporting.</param>
    /// <param name="errors">The target list collecting validation errors.</param>
    private void ValidateStepArguments(
        ActivityCatalogEntry entry,
        WorkflowStep step,
        string prefix,
        List<WorkflowValidationError> errors)
    {
        foreach (var requiredKey in entry.RequiredParameters)
        {
            if (!step.Parameters.TryGetValue(requiredKey, out var value) || string.IsNullOrWhiteSpace(value))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.required",
                    $"{prefix}.parameters.{requiredKey}",
                    $"Activity '{entry.ActivityType}' requires a non-empty '{requiredKey}' parameter."));
            }
        }

        var allowed = new HashSet<string>(entry.AllowedParameters, StringComparer.Ordinal);
        foreach (var key in step.Parameters.Keys)
        {
            if (!allowed.Contains(key))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.unsupported",
                    $"{prefix}.parameters.{key}",
                    $"Parameter '{key}' is not supported by activity '{entry.ActivityType}'."));
            }
        }

        if (step.Parameters.TryGetValue("outputKey", out var outputKey) &&
            !string.IsNullOrWhiteSpace(outputKey) &&
            !SafeIdentifierRegex().IsMatch(outputKey.Trim()))
        {
            errors.Add(new WorkflowValidationError(
                "workflow.activity.parameter.invalid",
                $"{prefix}.parameters.outputKey",
                "Parameter 'outputKey' must be 1-64 characters using letters, digits, '.', '_', or '-'."));
        }

        switch (entry.ActivityType.ToLowerInvariant())
        {
            case "http.request":
                ValidateHttpStep(step, prefix, errors);
                break;

            case "delay":
                ValidateDelayStep(step, prefix, errors);
                break;

            case "data.transform":
                ValidateDataTransformStep(step, prefix, errors);
                break;
        }
    }

    /// <summary>
    /// Validates parameters and static security rules for an <c>http.request</c> step.
    /// </summary>
    /// <param name="step">The workflow step.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private void ValidateHttpStep(WorkflowStep step, string prefix, List<WorkflowValidationError> errors)
    {
        var settings = httpOptions.Value;

        if (step.Parameters.TryGetValue("method", out var method) && !string.IsNullOrWhiteSpace(method))
        {
            if (!SupportedHttpMethods.Contains(method.Trim()))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.method.invalid",
                    $"{prefix}.parameters.method",
                    $"HTTP method '{method}' is not supported."));
            }
        }

        if (step.Parameters.TryGetValue("url", out var url) && !string.IsNullOrWhiteSpace(url))
        {
            if (!destinationPolicy.TryValidateUri(url, out _, out var uriFailure))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.url.invalid",
                    $"{prefix}.parameters.url",
                    uriFailure ?? "HTTP URL violates server policy."));
            }
        }

        if (step.Parameters.TryGetValue("timeoutSeconds", out var rawTimeout) && !string.IsNullOrWhiteSpace(rawTimeout))
        {
            if (!int.TryParse(rawTimeout.Trim(), out var timeoutSeconds) ||
                timeoutSeconds < 1 ||
                timeoutSeconds > settings.MaxTimeoutSeconds)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.timeout.invalid",
                    $"{prefix}.parameters.timeoutSeconds",
                    $"Parameter 'timeoutSeconds' must be an integer between 1 and {settings.MaxTimeoutSeconds}."));
            }
        }

        if (step.Parameters.TryGetValue("body", out var body) && !string.IsNullOrEmpty(body))
        {
            if (Encoding.UTF8.GetByteCount(body) > settings.MaxRequestBodyBytes)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.body.too_large",
                    $"{prefix}.parameters.body",
                    $"Request body exceeds maximum allowed size of {settings.MaxRequestBodyBytes} bytes."));
            }

            if (step.Parameters.TryGetValue("method", out var bodyMethod) &&
                (string.Equals(bodyMethod.Trim(), "GET", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(bodyMethod.Trim(), "HEAD", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.body.disallowed",
                    $"{prefix}.parameters.body",
                    $"HTTP method '{bodyMethod.Trim().ToUpperInvariant()}' cannot include a request body."));
            }
        }

        if (step.Parameters.TryGetValue("headers", out var headersJson) && !string.IsNullOrWhiteSpace(headersJson))
        {
            ValidateHttpHeaders(headersJson, prefix, errors);
        }
    }

    /// <summary>
    /// Parses and validates the optional JSON headers dictionary for an <c>http.request</c> step.
    /// </summary>
    /// <param name="headersJson">The raw JSON object string.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private void ValidateHttpHeaders(string headersJson, string prefix, List<WorkflowValidationError> errors)
    {
        Dictionary<string, string>? headers;
        try
        {
            headers = JsonSerializer.Deserialize<Dictionary<string, string>>(headersJson);
        }
        catch (JsonException)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.http.headers.invalid",
                $"{prefix}.parameters.headers",
                "Parameter 'headers' must be a valid JSON object mapping header names to string values."));
            return;
        }

        if (headers is null)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.http.headers.invalid",
                $"{prefix}.parameters.headers",
                "Parameter 'headers' must be a valid JSON object."));
            return;
        }

        if (headers.Count > 20)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.http.headers.too_many",
                $"{prefix}.parameters.headers",
                "HTTP step must not define more than 20 headers."));
            return;
        }

        foreach (var (name, value) in headers)
        {
            if (!destinationPolicy.TryValidateHeader(name, value, out var headerFailure))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.http.header.disallowed",
                    $"{prefix}.parameters.headers",
                    headerFailure ?? $"Header '{name}' is not permitted."));
            }
        }
    }

    /// <summary>
    /// Validates duration bounds for a <c>delay</c> step.
    /// </summary>
    /// <param name="step">The workflow step.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private void ValidateDelayStep(WorkflowStep step, string prefix, List<WorkflowValidationError> errors)
    {
        var settings = delayOptions.Value;

        if (!step.Parameters.TryGetValue("durationMs", out var rawDuration) || string.IsNullOrWhiteSpace(rawDuration))
        {
            return;
        }

        if (!int.TryParse(rawDuration.Trim(), out var durationMs) ||
            durationMs < settings.MinDurationMilliseconds ||
            durationMs > settings.MaxDurationMilliseconds)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.delay.duration.invalid",
                $"{prefix}.parameters.durationMs",
                $"Parameter 'durationMs' must be an integer between {settings.MinDurationMilliseconds} and {settings.MaxDurationMilliseconds}."));
        }
    }

    /// <summary>
    /// Validates operation name and operation-specific parameters for a <c>data.transform</c> step.
    /// </summary>
    /// <param name="step">The workflow step.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateDataTransformStep(WorkflowStep step, string prefix, List<WorkflowValidationError> errors)
    {
        if (!step.Parameters.TryGetValue("operation", out var rawOperation) || string.IsNullOrWhiteSpace(rawOperation))
        {
            return;
        }

        var operation = rawOperation.Trim().ToLowerInvariant();
        if (!SupportedTransformOperations.Contains(operation))
        {
            errors.Add(new WorkflowValidationError(
                "workflow.transform.operation.unsupported",
                $"{prefix}.parameters.operation",
                $"Transform operation '{rawOperation}' is not supported."));
            return;
        }

        switch (operation)
        {
            case "uppercase":
            case "lowercase":
            case "trim":
                RequireParameter(step, "input", prefix, errors);
                break;

            case "concat":
            case "add":
            case "subtract":
            case "multiply":
            case "divide":
                RequireParameter(step, "left", prefix, errors);
                RequireParameter(step, "right", prefix, errors);
                break;

            case "format":
                RequireParameter(step, "template", prefix, errors);
                if (step.Parameters.TryGetValue("values", out var valuesJson) && !string.IsNullOrWhiteSpace(valuesJson))
                {
                    try
                    {
                        var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(valuesJson);
                        if (parsed is null)
                        {
                            errors.Add(new WorkflowValidationError(
                                "workflow.transform.values.invalid",
                                $"{prefix}.parameters.values",
                                "Parameter 'values' must be a valid JSON object of string values."));
                        }
                    }
                    catch (JsonException)
                    {
                        errors.Add(new WorkflowValidationError(
                            "workflow.transform.values.invalid",
                            $"{prefix}.parameters.values",
                            "Parameter 'values' must be a valid JSON object of string values."));
                    }
                }
                break;

            case "json.select":
                RequireParameter(step, "input", prefix, errors);
                RequireParameter(step, "propertyPath", prefix, errors);
                if (step.Parameters.TryGetValue("propertyPath", out var path) &&
                    !string.IsNullOrWhiteSpace(path) &&
                    !JsonPropertyPathRegex().IsMatch(path.Trim()))
                {
                    errors.Add(new WorkflowValidationError(
                        "workflow.transform.property_path.invalid",
                        $"{prefix}.parameters.propertyPath",
                        $"Parameter 'propertyPath' must be a dot-separated path of 1-{DataTransformActivity.MaxPropertyPathDepth} alphanumeric property names."));
                }
                break;
        }
    }

    /// <summary>
    /// Ensures a required step parameter is present and non-empty.
    /// </summary>
    /// <param name="step">The workflow step.</param>
    /// <param name="parameterName">The required parameter key.</param>
    /// <param name="prefix">The field path prefix.</param>
    /// <param name="errors">The target error list.</param>
    private static void RequireParameter(
        WorkflowStep step,
        string parameterName,
        string prefix,
        List<WorkflowValidationError> errors)
    {
        if (!step.Parameters.TryGetValue(parameterName, out var value) || string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new WorkflowValidationError(
                "workflow.activity.parameter.required",
                $"{prefix}.parameters.{parameterName}",
                $"Transform operation requires a non-empty '{parameterName}' parameter."));
        }
    }

    /// <summary>
    /// Constructs the Stage 04 activity catalog table.
    /// </summary>
    /// <returns>A case-insensitive dictionary of activity catalog entries.</returns>
    private static Dictionary<string, ActivityCatalogEntry> CreateEntries()
    {
        ActivityCatalogEntry[] list =
        [
            new(
                "core.noop",
                "No-Operation",
                ActivitySupportStatus.Executable,
                RequiredParameters: [],
                AllowedParameters: ["label"]),
            new(
                "core.log",
                "Structured Log",
                ActivitySupportStatus.Executable,
                RequiredParameters: ["message"],
                AllowedParameters: ["message", "level"]),
            new(
                "http.request",
                "HTTP Request",
                ActivitySupportStatus.Executable,
                RequiredParameters: ["url", "method"],
                AllowedParameters: ["url", "method", "headers", "body", "timeoutSeconds", "outputKey"]),
            new(
                "delay",
                "Delay",
                ActivitySupportStatus.Executable,
                RequiredParameters: ["durationMs"],
                AllowedParameters: ["durationMs"]),
            new(
                "data.transform",
                "Data Transform",
                ActivitySupportStatus.Executable,
                RequiredParameters: ["operation"],
                AllowedParameters: ["operation", "input", "left", "right", "separator", "template", "values", "propertyPath", "outputKey"]),
            new(
                "workflow.subflow",
                "Sub-Workflow Invocation",
                ActivitySupportStatus.NotImplemented,
                RequiredParameters: [],
                AllowedParameters: [])
        ];

        return list.ToDictionary(static entry => entry.ActivityType, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Compiled regular expression matching safe step output key identifiers.
    /// </summary>
    /// <returns>The compiled identifier <see cref="Regex"/>.</returns>
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$")]
    private static partial Regex SafeIdentifierRegex();

    /// <summary>
    /// Compiled regular expression matching safe dot-separated JSON property paths.
    /// </summary>
    /// <returns>The compiled property path <see cref="Regex"/>.</returns>
    [GeneratedRegex(@"^[a-zA-Z0-9_-]+(\.[a-zA-Z0-9_-]+){0,7}$")]
    private static partial Regex JsonPropertyPathRegex();
}
