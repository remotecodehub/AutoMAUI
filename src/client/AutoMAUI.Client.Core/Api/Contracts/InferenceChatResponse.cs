namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP response payload returned by <c>POST /api/inference/chat</c>.
/// </summary>
/// <param name="ProviderName">The logical name of the inference provider that served the request.</param>
/// <param name="ModelId">The model identifier reported by the server, if available.</param>
/// <param name="Reply">The assistant text response produced by the model.</param>
/// <param name="LatencyMilliseconds">Measured server-side inference latency in milliseconds.</param>
/// <param name="CompletedAtUtc">UTC timestamp when generation completed.</param>
public sealed record InferenceChatResponse(
    string ProviderName,
    string? ModelId,
    string Reply,
    double LatencyMilliseconds,
    DateTimeOffset CompletedAtUtc);
