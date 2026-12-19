namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for creating a scoped API key via <c>POST /api/v1/api-keys</c>.</summary>
public sealed record CreateApiKeyRequest(
    string Name,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAtUtc = null);
