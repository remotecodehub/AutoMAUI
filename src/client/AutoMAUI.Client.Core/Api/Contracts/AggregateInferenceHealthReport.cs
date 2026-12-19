namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Aggregate inference health report summarizing all configured and active inference instances.
/// </summary>
public sealed record AggregateInferenceHealthReport(
    InferenceHealthAggregateStatus AggregateStatus,
    DateTimeOffset CheckedAtUtc,
    int HealthyCount,
    int TotalCheckedCount,
    IReadOnlyList<InferenceInstanceHealthReport> Instances);
