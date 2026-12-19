namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Envelope returned by <c>GET /api/v1/provider-profiles</c>.</summary>
public sealed record ProviderProfileListResponse(
    IReadOnlyList<ProviderAccountProfileResponse> Items,
    int Count);
