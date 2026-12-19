namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for updating a provider account profile via <c>PUT /api/v1/provider-profiles/{id}</c>.</summary>
public sealed record UpdateProviderProfileRequest(
    string Name,
    string? AccountLabel = null,
    string? SecretReference = null,
    string? ProviderMetadataJson = null,
    bool IsDefault = false,
    bool IsEnabled = true);
