using Elsa.Workflows;
using Microsoft.Extensions.Logging;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Minimal deterministic Elsa activity that emits a safe structured log entry without executing arbitrary code.
/// </summary>
internal sealed class CoreLogActivity : CodeActivity
{
    /// <summary>
    /// Gets or sets the workflow step identifier for structured log correlation.
    /// </summary>
    public string StepId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the message text to record.
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional log level name (<c>Information</c>, <c>Debug</c>, or <c>Warning</c>).
    /// </summary>
    public string? Level { get; set; }

    /// <summary>
    /// Emits a structured log message while honoring cancellation.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    protected override void Execute(ActivityExecutionContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var logger = context.GetRequiredService<ILogger<CoreLogActivity>>();
        var bag = WorkflowStepOutputBag.GetOrCreate(context.WorkflowExecutionContext);
        var resolvedMessage = bag.ResolvePlaceholders(Message);
        var logLevel = ResolveLogLevel(Level);

        logger.Log(
            logLevel,
            "Workflow step {StepId} in instance {WorkflowInstanceId}: {Message}",
            StepId,
            context.WorkflowExecutionContext.Id,
            resolvedMessage);
    }

    /// <summary>
    /// Resolves a safe <see cref="LogLevel"/> from the configured level string.
    /// </summary>
    /// <param name="level">The optional level name.</param>
    /// <returns>The mapped <see cref="LogLevel"/>, defaulting to <see cref="LogLevel.Information"/>.</returns>
    private static LogLevel ResolveLogLevel(string? level)
    {
        if (string.IsNullOrWhiteSpace(level))
        {
            return LogLevel.Information;
        }

        return level.Trim().ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            "warning" or "warn" => LogLevel.Warning,
            _ => LogLevel.Information
        };
    }
}
