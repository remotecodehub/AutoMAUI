using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Default ownership and actor context used outside an HTTP request or when no authenticated identity context is configured.
/// </summary>
/// <param name="options">Configured manifest registry options.</param>
internal sealed class DefaultManifestOwnerContext(
    IOptions<ManifestRegistryOptions> options) : IManifestOwnerContext
{
    /// <summary>
    /// Gets the configured default owner scope.
    /// </summary>
    /// <returns>The normalized default owner scope.</returns>
    public string GetCurrentOwnerScope()
    {
        return CustomActionManifestRegistration.NormalizeOwnerScope(options.Value.DefaultOwnerScope);
    }

    /// <summary>
    /// Gets the default system actor identifier.
    /// </summary>
    /// <returns>The default actor identifier.</returns>
    public string GetCurrentActor() => "system";
}
