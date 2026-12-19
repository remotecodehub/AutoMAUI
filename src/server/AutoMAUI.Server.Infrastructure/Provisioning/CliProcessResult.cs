namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Captures the exit code and standard output/error streams of a bounded external CLI invocation.
/// </summary>
/// <param name="ExitCode">Process exit code (<c>0</c> indicates success).</param>
/// <param name="StandardOutput">Captured stdout text.</param>
/// <param name="StandardError">Captured stderr text.</param>
/// <param name="TimedOut">Whether the process was terminated because it exceeded its configured timeout.</param>
internal sealed record CliProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut = false)
{
    /// <summary>
    /// Gets a value indicating whether the process completed within timeout with exit code 0.
    /// </summary>
    public bool IsSuccess => !TimedOut && ExitCode == 0;
}
