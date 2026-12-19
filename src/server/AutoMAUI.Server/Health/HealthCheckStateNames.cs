namespace AutoMAUI.Server.Health;

/// <summary>
/// Defines standardized granular operational state values emitted in ASP.NET Core Health Check responses.
/// </summary>
internal static class HealthCheckStateNames
{
    /// <summary>Key in health check data dictionary holding the granular operational state.</summary>
    internal const string StateKey = "state";

    /// <summary>Indicates the subsystem or dependency is intentionally not configured.</summary>
    internal const string Unconfigured = "unconfigured";

    /// <summary>Indicates the subsystem is configured but not yet initialized or locally available.</summary>
    internal const string Configured = "configured";

    /// <summary>Indicates the configured dependency is currently unreachable or unavailable.</summary>
    internal const string Unavailable = "unavailable";

    /// <summary>Indicates the subsystem is misconfigured, failing, or shutting down.</summary>
    internal const string Unhealthy = "unhealthy";

    /// <summary>Indicates the subsystem is configured, initialized, and ready to serve requests.</summary>
    internal const string Ready = "ready";
}
