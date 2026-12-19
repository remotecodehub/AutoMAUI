namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Exception thrown when an inference provisioning domain invariant or lifecycle transition rule is violated.
/// </summary>
public sealed class ProvisioningDomainException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProvisioningDomainException"/> class.
    /// </summary>
    /// <param name="message">The invariant violation message.</param>
    public ProvisioningDomainException(string message)
        : base(message)
    {
    }
}
