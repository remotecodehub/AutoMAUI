namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Abstraction for running supported local CLI tools (such as <c>colab</c>) with environment-injected secrets,
/// bounded timeouts, and deterministic testability.
/// </summary>
internal interface ICliProcessRunner
{
    /// <summary>
    /// Executes an external process with explicit arguments, environment variables, and a bounded timeout.
    /// </summary>
    Task<CliProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? environmentVariables,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
