using AutoMAUI.Server.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies lifecycle state evaluation for <see cref="ApplicationReadinessHealthCheck"/>.
/// </summary>
public sealed class ApplicationReadinessHealthCheckTests
{
    /// <summary>
    /// Ensures readiness reports unhealthy before the host finishes starting.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CheckHealthAsync_BeforeApplicationStarted_ReturnsUnhealthy()
    {
        using var lifetime = new FakeHostApplicationLifetime();
        var check = new ApplicationReadinessHealthCheck(lifetime);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("Server is starting.", result.Description);
    }

    /// <summary>
    /// Ensures readiness reports healthy once the host has started.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CheckHealthAsync_AfterApplicationStarted_ReturnsHealthy()
    {
        using var lifetime = new FakeHostApplicationLifetime();
        lifetime.TriggerStarted();
        var check = new ApplicationReadinessHealthCheck(lifetime);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal("Server is ready to receive requests.", result.Description);
    }

    /// <summary>
    /// Ensures readiness reports unhealthy when graceful shutdown is in progress.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CheckHealthAsync_WhenApplicationStopping_ReturnsUnhealthy()
    {
        using var lifetime = new FakeHostApplicationLifetime();
        lifetime.TriggerStarted();
        lifetime.StopApplication();
        var check = new ApplicationReadinessHealthCheck(lifetime);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("Server is shutting down.", result.Description);
    }

    /// <summary>
    /// Ensures readiness honors cancellation tokens.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CheckHealthAsync_WhenCanceled_ThrowsOperationCanceledException()
    {
        using var lifetime = new FakeHostApplicationLifetime();
        var check = new ApplicationReadinessHealthCheck(lifetime);
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => check.CheckHealthAsync(new HealthCheckContext(), cancellationTokenSource.Token));
    }
}
