using AutoPackages.Abstractions.Context;

namespace AutoSerialization.Secrets;

/// <summary>
/// Decorator for <see cref="IServiceLogger"/> that automatically redacts registered secret values
/// using <see cref="ISecretMasker"/> before logging.
/// </summary>
public sealed class MaskingServiceLogger : IServiceLogger
{
    private readonly IServiceLogger? _innerLogger;
    private readonly ISecretMasker _masker;

    public MaskingServiceLogger(IServiceLogger? innerLogger, ISecretMasker masker)
    {
        _innerLogger = innerLogger;
        _masker = masker ?? throw new ArgumentNullException(nameof(masker));
    }

    public void LogDebug(string message)
    {
        _innerLogger?.LogDebug(_masker.Mask(message));
    }

    public void LogInfo(string message)
    {
        _innerLogger?.LogInfo(_masker.Mask(message));
    }

    public void LogWarning(string message)
    {
        _innerLogger?.LogWarning(_masker.Mask(message));
    }

    public void LogError(string message, Exception? exception = null)
    {
        _innerLogger?.LogError(_masker.Mask(message), exception);
    }
}
