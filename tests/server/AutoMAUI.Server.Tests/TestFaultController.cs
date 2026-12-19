using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Test-only controller used to exercise the live ASP.NET Core exception handling pipeline.
/// </summary>
[ApiController]
[Route("_test")]
public sealed class TestFaultController : ControllerBase
{
    /// <summary>
    /// Intentionally throws an unhandled exception to verify Problem Details middleware behavior.
    /// </summary>
    /// <returns>Never returns because an exception is always thrown.</returns>
    [HttpGet("unhandled-error")]
    public IActionResult ThrowUnhandledError()
    {
        throw new InvalidOperationException("Internal secret failure detail");
    }
}
