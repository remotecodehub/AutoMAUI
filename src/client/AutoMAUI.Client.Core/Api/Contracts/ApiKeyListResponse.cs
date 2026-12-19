namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Envelope returned by <c>GET /api/v1/api-keys</c>.</summary>
public sealed record ApiKeyListResponse(
    IReadOnlyList<ApiKeyMetadata> Items,
    int Count);
