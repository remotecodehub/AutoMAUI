using System.Diagnostics;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Default <see cref="ICliProcessRunner"/> using <see cref="Process"/> with <c>UseShellExecute = false</c>,
/// argument list binding (never shell interpolation), environment variable injection, and bounded timeouts.
/// </summary>
internal sealed class SystemCliProcessRunner : ICliProcessRunner
{
    /// <summary>
    /// Executes an external process safely with explicit argument tokens and environment variables.
    /// </summary>
    public async Task<CliProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? environmentVariables,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (environmentVariables is not null)
        {
            foreach (var (key, value) in environmentVariables)
            {
                startInfo.Environment[key] = value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new CliProcessResult(-1, string.Empty, $"Failed to start '{fileName}'.");
            }
        }
        catch (Exception ex)
        {
            return new CliProcessResult(-1, string.Empty, $"Executable '{fileName}' could not be launched: {ex.Message}");
        }

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(linkedCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(linkedCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return new CliProcessResult(process.ExitCode, stdout, stderr, TimedOut: false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            return new CliProcessResult(-1, string.Empty, $"Command '{fileName}' timed out after {timeout.TotalSeconds:0}s.", TimedOut: true);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
    }

    /// <summary>
    /// Best-effort process tree termination on timeout or cancellation.
    /// </summary>
    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
        }
    }
}
