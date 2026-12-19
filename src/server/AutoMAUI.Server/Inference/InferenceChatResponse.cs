namespace AutoMAUI.Server.Inference;

/// <summary>
/// HTTP response payload returned by <c>POST /api/inference/chat</c>.
/// </summary>
/// <param name="ProviderName">The logical name of the configured provider.</param>
/// <param name="ModelId">The model identifier reported by the provider, if available.</param>
/// <param name="Reply">The generated assistant text reply.</param>
/// <param name="LatencyMilliseconds">Measured end-to-end generation latency in milliseconds.</param>
/// <param name="CompletedAtUtc">UTC timestamp when generation completed.</param>
public sealed record InferenceChatResponse(
    string ProviderName,
    string? ModelId,
    string Reply,
    double LatencyMilliseconds,
    DateTimeOffset CompletedAtUtc);
