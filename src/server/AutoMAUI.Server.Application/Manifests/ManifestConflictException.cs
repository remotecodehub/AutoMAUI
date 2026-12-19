namespace AutoMAUI.Server.Application.Manifests;

/// <summary>
/// Exception thrown by persistence ports when a manifest registration or update conflicts with existing state or concurrency tokens.
/// </summary>
public sealed class ManifestConflictException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManifestConflictException"/> class.
    /// </summary>
    /// <param name="message">The conflict description.</param>
    public ManifestConflictException(string message)
        : base(message)
    {
    }
}
