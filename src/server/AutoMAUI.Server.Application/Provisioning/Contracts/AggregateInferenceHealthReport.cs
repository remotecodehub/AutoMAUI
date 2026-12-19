using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Aggregate inference health report summarizing all configured and active inference instances.
/// </summary>
/// <param name="AggregateStatus">The aggregate health classification (Healthy, Degraded, Unhealthy, NotConfigured).</param>
/// <param name="CheckedAtUtc">The UTC timestamp when the health check sweep completed.</param>
/// <param name="HealthyCount">Count of instances passing both <c>/v1/models</c> and generation smoke-test checks.</param>
/// <param name="TotalCheckedCount">Total number of configured/active instances evaluated.</param>
/// <param name="Instances">Individual health reports for every evaluated instance.</param>
public sealed record AggregateInferenceHealthReport(
    InferenceHealthAggregateStatus AggregateStatus,
    DateTimeOffset CheckedAtUtc,
    int HealthyCount,
    int TotalCheckedCount,
    IReadOnlyList<InferenceInstanceHealthReport> Instances);
