namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents the structured JSON response emitted by <c>GET /health/live</c> and <c>GET /health/ready</c>.
/// </summary>
/// <param name="Service">The reported server service name.</param>
/// <param name="Status">The aggregate health status (<c>Healthy</c>, <c>Degraded</c>, or <c>Unhealthy</c>).</param>
/// <param name="TotalDurationMs">The total evaluation duration in milliseconds.</param>
/// <param name="Checks">The individual health check entries keyed by check name.</param>
public sealed record ServerHealthResponse(
    string Service,
    string Status,
    double TotalDurationMs,
    IReadOnlyDictionary<string, ServerHealthCheckEntry> Checks);
