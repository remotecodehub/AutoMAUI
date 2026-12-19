using AutoMAUI.Server.Application.Configuration;
using Elsa.Workflows;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Deterministic, cancellation-aware asynchronous delay activity bounded by server configuration.
/// </summary>
internal sealed class DelayActivity : Activity
{
    /// <summary>
    /// Gets or sets the workflow step identifier.
    /// </summary>
    public string StepId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the delay duration in milliseconds.
    /// </summary>
    public int DurationMs { get; set; }

    /// <summary>
    /// Waits asynchronously for the validated duration using <see cref="TimeProvider"/> while honoring cancellation.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    /// <returns>A value task representing the asynchronous delay.</returns>
    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        var options = context.GetRequiredService<IOptions<DelayActivityOptions>>().Value;
        if (DurationMs < options.MinDurationMilliseconds || DurationMs > options.MaxDurationMilliseconds)
        {
            throw new WorkflowActivityExecutionException(
                $"Delay duration {DurationMs} ms is outside the permitted range [{options.MinDurationMilliseconds}, {options.MaxDurationMilliseconds}] ms.");
        }

        if (context.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        if (DurationMs > 0)
        {
            var timeProvider = context.GetRequiredService<TimeProvider>();
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(DurationMs), timeProvider, context.CancellationToken);
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                // Return without throwing so Elsa observes cancellation cleanly instead of faulting the workflow
                // and racing with WorkflowExecutionContext.CancelWorkflow().
                return;
            }
        }

        if (context.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        await context.CompleteActivityAsync();
    }
}
