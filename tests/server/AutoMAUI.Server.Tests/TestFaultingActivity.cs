using Elsa.Workflows;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Test-only Elsa activity that deterministically throws an exception to verify runtime fault handling.
/// </summary>
internal sealed class TestFaultingActivity : CodeActivity
{
    /// <summary>
    /// Throws an exception to simulate an activity runtime fault inside Elsa.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    protected override void Execute(ActivityExecutionContext context)
    {
        throw new InvalidOperationException("Internal sensitive Elsa activity exception");
    }
}
