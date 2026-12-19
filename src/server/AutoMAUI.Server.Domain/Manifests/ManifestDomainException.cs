namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Exception thrown when a custom action manifest domain invariant or lifecycle transition rule is violated.
/// </summary>
public sealed class ManifestDomainException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManifestDomainException"/> class.
    /// </summary>
    /// <param name="message">The invariant violation message.</param>
    public ManifestDomainException(string message)
        : base(message)
    {
    }
}
