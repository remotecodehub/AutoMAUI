using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using Elsa.Workflows;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Deterministic, declarative data transformation activity supporting an explicit closed set of safe operations.
/// </summary>
internal sealed partial class DataTransformActivity : CodeActivity
{
    /// <summary>
    /// Maximum segment depth allowed for <c>json.select</c> property paths.
    /// </summary>
    internal const int MaxPropertyPathDepth = 8;

    /// <summary>
    /// Gets or sets the workflow step identifier.
    /// </summary>
    public string StepId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the canonical transformation operation name.
    /// </summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the single input value for unary string or JSON operations.
    /// </summary>
    public string? Input { get; set; }

    /// <summary>
    /// Gets or sets the left operand for concatenation or numeric arithmetic operations.
    /// </summary>
    public string? Left { get; set; }

    /// <summary>
    /// Gets or sets the right operand for concatenation or numeric arithmetic operations.
    /// </summary>
    public string? Right { get; set; }

    /// <summary>
    /// Gets or sets the optional separator used by the <c>concat</c> operation.
    /// </summary>
    public string? Separator { get; set; }

    /// <summary>
    /// Gets or sets the explicit template string used by the <c>format</c> operation.
    /// </summary>
    public string? Template { get; set; }

    /// <summary>
    /// Gets or sets the JSON object mapping explicit placeholder names to values for the <c>format</c> operation.
    /// </summary>
    public string? ValuesJson { get; set; }

    /// <summary>
    /// Gets or sets the dot-separated property path used by the <c>json.select</c> operation.
    /// </summary>
    public string? PropertyPath { get; set; }

    /// <summary>
    /// Gets or sets an optional output key under which the transformation result is published.
    /// </summary>
    public string? OutputKey { get; set; }

    /// <summary>
    /// Executes the declarative transformation, enforces output bounds, and stores the result in the step output bag.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    protected override void Execute(ActivityExecutionContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var options = context.GetRequiredService<IOptions<DataTransformActivityOptions>>().Value;
        var bag = WorkflowStepOutputBag.GetOrCreate(context.WorkflowExecutionContext);

        var result = Operation.Trim().ToLowerInvariant() switch
        {
            "concat" => ExecuteConcat(bag),
            "format" => ExecuteFormat(bag),
            "uppercase" => bag.ResolvePlaceholders(Input).ToUpperInvariant(),
            "lowercase" => bag.ResolvePlaceholders(Input).ToLowerInvariant(),
            "trim" => bag.ResolvePlaceholders(Input).Trim(),
            "add" => ExecuteArithmetic(bag, static (a, b) => checked(a + b)),
            "subtract" => ExecuteArithmetic(bag, static (a, b) => checked(a - b)),
            "multiply" => ExecuteArithmetic(bag, static (a, b) => checked(a * b)),
            "divide" => ExecuteDivide(bag),
            "json.select" => ExecuteJsonSelect(bag),
            _ => throw new WorkflowActivityExecutionException(
                $"Data transform failed: unsupported operation '{Operation}'.")
        };

        if (result.Length > options.MaxOutputLength)
        {
            throw new WorkflowActivityExecutionException(
                $"Data transform failed: output exceeded maximum allowed length of {options.MaxOutputLength} characters.");
        }

        bag.Set($"{StepId}.result", result, persist: true);
        if (!string.IsNullOrWhiteSpace(OutputKey))
        {
            bag.Set(OutputKey.Trim(), result, persist: true);
        }
    }

    /// <summary>
    /// Concatenates resolved left, optional separator, and right values.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <returns>The concatenated string.</returns>
    private string ExecuteConcat(WorkflowStepOutputBag bag)
    {
        var left = bag.ResolvePlaceholders(Left);
        var right = bag.ResolvePlaceholders(Right);
        var separator = Separator ?? string.Empty;
        return string.Concat(left, separator, right);
    }

    /// <summary>
    /// Replaces explicit <c>{key}</c> tokens in <see cref="Template"/> using entries from <see cref="ValuesJson"/>.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <returns>The formatted string.</returns>
    private string ExecuteFormat(WorkflowStepOutputBag bag)
    {
        var template = Template ?? string.Empty;
        Dictionary<string, string>? values;
        try
        {
            values = string.IsNullOrWhiteSpace(ValuesJson)
                ? []
                : JsonSerializer.Deserialize<Dictionary<string, string>>(ValuesJson);
        }
        catch (JsonException exception)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: 'values' must be a valid JSON object of string key/value pairs.",
                exception);
        }

        if (values is null)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: 'values' must be a valid JSON object of string key/value pairs.");
        }

        var resolvedValues = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, rawValue) in values)
        {
            resolvedValues[key] = bag.ResolvePlaceholders(rawValue);
        }

        return FormatTokenRegex().Replace(template, match =>
        {
            var token = match.Groups[1].Value;
            if (!resolvedValues.TryGetValue(token, out var replacement))
            {
                throw new WorkflowActivityExecutionException(
                    $"Data transform failed: missing format value for placeholder '{token}'.");
            }

            return replacement;
        });
    }

    /// <summary>
    /// Parses decimal operands and executes a checked binary arithmetic operation.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <param name="operation">The arithmetic operation to apply.</param>
    /// <returns>The invariant-culture string representation of the numeric result.</returns>
    private string ExecuteArithmetic(WorkflowStepOutputBag bag, Func<decimal, decimal, decimal> operation)
    {
        var (left, right) = ParseDecimalOperands(bag);

        try
        {
            var computed = operation(left, right);
            return computed.ToString(CultureInfo.InvariantCulture);
        }
        catch (OverflowException exception)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: arithmetic operation resulted in numeric overflow.",
                exception);
        }
    }

    /// <summary>
    /// Parses decimal operands and performs checked division while rejecting division by zero.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <returns>The invariant-culture quotient string.</returns>
    private string ExecuteDivide(WorkflowStepOutputBag bag)
    {
        var (left, right) = ParseDecimalOperands(bag);
        if (right == 0m)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: division by zero is not allowed.");
        }

        try
        {
            var computed = checked(left / right);
            return computed.ToString(CultureInfo.InvariantCulture);
        }
        catch (OverflowException exception)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: arithmetic operation resulted in numeric overflow.",
                exception);
        }
    }

    /// <summary>
    /// Parses <see cref="Left"/> and <see cref="Right"/> operands as invariant-culture decimals.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <returns>The parsed left and right decimal values.</returns>
    private (decimal Left, decimal Right) ParseDecimalOperands(WorkflowStepOutputBag bag)
    {
        var leftText = bag.ResolvePlaceholders(Left).Trim();
        var rightText = bag.ResolvePlaceholders(Right).Trim();

        if (!decimal.TryParse(leftText, NumberStyles.Number, CultureInfo.InvariantCulture, out var left))
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: 'left' operand must be a valid decimal number.");
        }

        if (!decimal.TryParse(rightText, NumberStyles.Number, CultureInfo.InvariantCulture, out var right))
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: 'right' operand must be a valid decimal number.");
        }

        return (left, right);
    }

    /// <summary>
    /// Parses structured JSON input and selects a value along an explicit, bounded dot-separated property path.
    /// </summary>
    /// <param name="bag">The scoped step output bag.</param>
    /// <returns>The string representation of the selected JSON value.</returns>
    private string ExecuteJsonSelect(WorkflowStepOutputBag bag)
    {
        var resolvedInput = bag.ResolvePlaceholders(Input);
        var path = (PropertyPath ?? string.Empty).Trim();
        var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0 || segments.Length > MaxPropertyPathDepth)
        {
            throw new WorkflowActivityExecutionException(
                $"Data transform failed: 'propertyPath' must contain 1 to {MaxPropertyPathDepth} segments.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(resolvedInput);
        }
        catch (JsonException exception)
        {
            throw new WorkflowActivityExecutionException(
                "Data transform failed: 'input' must be valid JSON for 'json.select'.",
                exception);
        }

        using (document)
        {
            var current = document.RootElement;
            foreach (var segment in segments)
            {
                if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out var next))
                {
                    throw new WorkflowActivityExecutionException(
                        $"Data transform failed: JSON property '{segment}' was not found along path '{path}'.");
                }

                current = next;
            }

            return current.ValueKind switch
            {
                JsonValueKind.String => current.GetString() ?? string.Empty,
                JsonValueKind.Null => string.Empty,
                _ => current.GetRawText()
            };
        }
    }

    /// <summary>
    /// Compiled regular expression matching explicit <c>{key}</c> format tokens.
    /// </summary>
    /// <returns>The compiled format token <see cref="Regex"/>.</returns>
    [GeneratedRegex(@"\{([a-zA-Z0-9._-]+)\}")]
    private static partial Regex FormatTokenRegex();
}
