using Elsa.Workflows;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Test-only Elsa activity that signals when entered and waits until cancellation is triggered.
/// </summary>
/// <param name="startedSignal">Completion source signaled when the activity begins executing.</param>
internal sealed class TestCancelableActivity(TaskCompletionSource startedSignal) : Activity
{
    /// <summary>
    /// Waits asynchronously until the Elsa execution cancellation token is canceled.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    /// <returns>A value task representing the cancellable wait.</returns>
    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        startedSignal.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken);
        await context.CompleteActivityAsync();
    }
}
