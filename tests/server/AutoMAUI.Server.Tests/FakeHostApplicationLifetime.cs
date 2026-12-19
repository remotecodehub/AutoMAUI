using Microsoft.Extensions.Hosting;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Controllable test double for <see cref="IHostApplicationLifetime"/>.
/// </summary>
internal sealed class FakeHostApplicationLifetime : IHostApplicationLifetime, IDisposable
{
    /// <summary>
    /// Cancellation token source backing <see cref="ApplicationStarted"/>.
    /// </summary>
    private readonly CancellationTokenSource _startedSource = new();

    /// <summary>
    /// Cancellation token source backing <see cref="ApplicationStopping"/>.
    /// </summary>
    private readonly CancellationTokenSource _stoppingSource = new();

    /// <summary>
    /// Cancellation token source backing <see cref="ApplicationStopped"/>.
    /// </summary>
    private readonly CancellationTokenSource _stoppedSource = new();

    /// <summary>
    /// Gets a token triggered when the simulated application has started.
    /// </summary>
    public CancellationToken ApplicationStarted => _startedSource.Token;

    /// <summary>
    /// Gets a token triggered when the simulated application is stopping.
    /// </summary>
    public CancellationToken ApplicationStopping => _stoppingSource.Token;

    /// <summary>
    /// Gets a token triggered when the simulated application has stopped.
    /// </summary>
    public CancellationToken ApplicationStopped => _stoppedSource.Token;

    /// <summary>
    /// Signals that the simulated application has started.
    /// </summary>
    public void TriggerStarted() => _startedSource.Cancel();

    /// <summary>
    /// Requests a simulated graceful shutdown.
    /// </summary>
    public void StopApplication() => _stoppingSource.Cancel();

    /// <summary>
    /// Releases internal cancellation token sources.
    /// </summary>
    public void Dispose()
    {
        _startedSource.Dispose();
        _stoppingSource.Dispose();
        _stoppedSource.Dispose();
    }
}
