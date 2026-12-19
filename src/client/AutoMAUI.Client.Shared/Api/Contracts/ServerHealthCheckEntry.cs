namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents a single named health check entry returned by AutoMAUI Server health endpoints.
/// </summary>
/// <param name="Status">The reported health status (for example, <c>Healthy</c>, <c>Degraded</c>, or <c>Unhealthy</c>).</param>
/// <param name="Description">An optional human-readable check description.</param>
/// <param name="DurationMs">The elapsed check duration in milliseconds.</param>
public sealed record ServerHealthCheckEntry(
    string Status,
    string? Description,
    double DurationMs);
