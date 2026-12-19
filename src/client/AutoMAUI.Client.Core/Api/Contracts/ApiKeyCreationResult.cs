namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>One-time response returned only when a new API key is created.</summary>
public sealed record ApiKeyCreationResult(
    ApiKeyMetadata Metadata,
    string PlaintextKey);
