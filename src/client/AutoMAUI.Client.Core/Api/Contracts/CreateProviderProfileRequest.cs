namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for creating a provider account profile via <c>POST /api/v1/provider-profiles</c>.</summary>
public sealed record CreateProviderProfileRequest(
    ComputeProviderKind Provider,
    string Name,
    string? AccountLabel = null,
    string? SecretReference = null,
    string? ProviderMetadataJson = null,
    bool IsDefault = false,
    bool IsEnabled = true);
