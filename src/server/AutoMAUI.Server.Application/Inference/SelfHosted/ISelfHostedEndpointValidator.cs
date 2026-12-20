namespace AutoMAUI.Server.Application.Inference.SelfHosted;

/// <summary>
/// Validates self-hosted inference endpoint URLs against SSRF, cloud metadata endpoints,
/// dangerous schemes, unauthorized loopback/private networks, and DNS rebinding.
/// </summary>
public interface ISelfHostedEndpointValidator
{
    /// <summary>
    /// Validates the supplied base URL and resolves its DNS addresses against SSRF rules.
    /// Private/LAN/loopback addresses are permitted ONLY when <paramref name="allowPrivateNetwork"/> is <see langword="true"/>,
    /// while cloud metadata endpoints and multicast/unspecified addresses are always blocked.
    /// </summary>
    Task<SelfHostedDestinationValidationResult> ValidateDestinationAsync(
        string baseUrl,
        bool allowPrivateNetwork,
        CancellationToken cancellationToken = default);
}
