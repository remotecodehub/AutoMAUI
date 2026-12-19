using Elsa.Workflows;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Minimal deterministic Elsa activity that completes immediately while honoring cancellation.
/// </summary>
internal sealed class CoreNoopActivity : CodeActivity
{
    /// <summary>
    /// Gets or sets the optional diagnostic label for this no-op step.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// Executes the no-op step and checks for cancellation.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    protected override void Execute(ActivityExecutionContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
