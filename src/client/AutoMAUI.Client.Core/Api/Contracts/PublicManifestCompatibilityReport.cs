namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Compares installed host components with public manifest versions and compatibility metadata.</summary>
public sealed record PublicManifestCompatibilityReport(bool IsCompatible, string ClientComponentId, string InstalledClientVersion, string? PublishedClientVersion, string InstalledServerVersion, string? PublishedServerVersion, bool ClientUpdateAvailable, bool ServerUpdateAvailable, string Diagnostic);
