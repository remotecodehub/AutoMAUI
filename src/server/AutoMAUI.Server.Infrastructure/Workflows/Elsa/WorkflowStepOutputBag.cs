using System.Text.RegularExpressions;
using Elsa.Workflows;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Stores bounded step outputs scoped to a single Elsa workflow execution for safe downstream consumption.
/// </summary>
internal sealed partial class WorkflowStepOutputBag
{
    /// <summary>
    /// Property key used to attach this bag to <see cref="WorkflowExecutionContext.Properties"/>.
    /// </summary>
    private const string ContextPropertyKey = "AutoMAUI.StepOutputs";

    /// <summary>
    /// In-memory outputs available to subsequent steps during the active workflow run.
    /// </summary>
    private readonly Dictionary<string, string> _runtimeOutputs = new(StringComparer.Ordinal);

    /// <summary>
    /// Safe outputs and metadata eligible for persistence on the execution record.
    /// </summary>
    private readonly Dictionary<string, string> _persistedOutputs = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the read-only dictionary of safe outputs to persist on the execution record.
    /// </summary>
    public IReadOnlyDictionary<string, string> PersistedOutputs => _persistedOutputs;

    /// <summary>
    /// Retrieves or creates the <see cref="WorkflowStepOutputBag"/> attached to the supplied Elsa workflow execution context.
    /// </summary>
    /// <param name="workflowExecutionContext">The active Elsa workflow execution context.</param>
    /// <returns>The scoped <see cref="WorkflowStepOutputBag"/> instance.</returns>
    public static WorkflowStepOutputBag GetOrCreate(WorkflowExecutionContext workflowExecutionContext)
    {
        ArgumentNullException.ThrowIfNull(workflowExecutionContext);

        if (workflowExecutionContext.Properties.TryGetValue(ContextPropertyKey, out var existing) &&
            existing is WorkflowStepOutputBag bag)
        {
            return bag;
        }

        var created = new WorkflowStepOutputBag();
        workflowExecutionContext.Properties[ContextPropertyKey] = created;
        return created;
    }

    /// <summary>
    /// Retrieves the <see cref="WorkflowStepOutputBag"/> from the supplied context if one was created.
    /// </summary>
    /// <param name="workflowExecutionContext">The completed Elsa workflow execution context.</param>
    /// <returns>The scoped <see cref="WorkflowStepOutputBag"/>, or <see langword="null"/> if none exists.</returns>
    public static WorkflowStepOutputBag? TryGet(WorkflowExecutionContext workflowExecutionContext)
    {
        ArgumentNullException.ThrowIfNull(workflowExecutionContext);

        return workflowExecutionContext.Properties.TryGetValue(ContextPropertyKey, out var existing) &&
               existing is WorkflowStepOutputBag bag
            ? bag
            : null;
    }

    /// <summary>
    /// Records an output value for downstream steps and optionally marks it for persistence on the execution record.
    /// </summary>
    /// <param name="key">The output key.</param>
    /// <param name="value">The output string value.</param>
    /// <param name="persist">Whether this output is safe to persist in the execution record.</param>
    public void Set(string key, string value, bool persist)
    {
        _runtimeOutputs[key] = value;

        if (persist)
        {
            _persistedOutputs[key] = value;
        }
    }

    /// <summary>
    /// Replaces explicit <c>{{key}}</c> placeholders in the input string using values produced by prior steps.
    /// </summary>
    /// <param name="input">The raw template or parameter string.</param>
    /// <returns>The resolved string with known placeholders substituted deterministically.</returns>
    public string ResolvePlaceholders(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        return PlaceholderRegex().Replace(input, match =>
        {
            var key = match.Groups[1].Value;
            return _runtimeOutputs.TryGetValue(key, out var value) ? value : match.Value;
        });
    }

    /// <summary>
    /// Compiled regular expression matching safe explicit <c>{{key}}</c> step-output placeholders.
    /// </summary>
    /// <returns>The compiled placeholder <see cref="Regex"/>.</returns>
    [GeneratedRegex(@"\{\{([a-zA-Z0-9._-]+)\}\}")]
    private static partial Regex PlaceholderRegex();
}
