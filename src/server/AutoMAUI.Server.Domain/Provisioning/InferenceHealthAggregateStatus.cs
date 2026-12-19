namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Aggregate health classification across all configured and active inference instances.
/// </summary>
public enum InferenceHealthAggregateStatus
{
    /// <summary>
    /// All active/configured inference instances passed authenticated model and smoke-test checks.
    /// </summary>
    Healthy = 0,

    /// <summary>
    /// At least one inference instance is healthy while one or more other instances are unhealthy or unavailable.
    /// </summary>
    Degraded = 1,

    /// <summary>
    /// One or more inference instances are configured/active, and none passed readiness checks.
    /// </summary>
    Unhealthy = 2,

    /// <summary>
    /// No external or provisioned inference instances are currently configured or active.
    /// </summary>
    NotConfigured = 3
}
