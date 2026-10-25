using AutoPackages.Abstractions.Context;

namespace AutoSerialization.Secrets;

/// <summary>
/// Decorator for <see cref="IServiceLogger"/> that automatically redacts registered secret values
/// using <see cref="ISecretMasker"/> before logging.
/// </summary>
/// <remarks>
/// Runtime logging boundaries (<see cref="AutomationSecretStore"/> and
/// <see cref="Context.AutomationExecutionContext"/>) apply this decorator automatically through
/// <see cref="Wrap"/>, so callers do not need to remember to wrap their loggers manually.
/// Exceptions passed to <see cref="LogError"/> whose text contains a registered secret are replaced
/// with a <see cref="SecretRedactedException"/> carrying only the masked text.
/// </remarks>
public sealed class MaskingServiceLogger : IServiceLogger
{
    private readonly IServiceLogger? _innerLogger;
    private readonly ISecretMasker _masker;

    public MaskingServiceLogger(IServiceLogger? innerLogger, ISecretMasker masker)
    {
        _innerLogger = innerLogger;
        _masker = masker ?? throw new ArgumentNullException(nameof(masker));
    }

    /// <summary>
    /// Gets the masker used to redact messages.
    /// </summary>
    public ISecretMasker Masker => _masker;

    /// <summary>
    /// Gets the underlying logger that receives redacted messages, if any.
    /// </summary>
    public IServiceLogger? InnerLogger => _innerLogger;

    /// <summary>
    /// Returns a logger guaranteed to mask secrets registered with <paramref name="masker"/>.
    /// If <paramref name="logger"/> is already a <see cref="MaskingServiceLogger"/> using the same
    /// masker instance, it is returned unchanged to avoid redundant nested decorators.
    /// </summary>
    /// <param name="logger">The logger to protect. May be <c>null</c>, in which case messages are discarded.</param>
    /// <param name="masker">The masker whose registered secrets must be redacted.</param>
    public static MaskingServiceLogger Wrap(IServiceLogger? logger, ISecretMasker masker)
    {
        ArgumentNullException.ThrowIfNull(masker);

        if (logger is MaskingServiceLogger existing && ReferenceEquals(existing._masker, masker))
        {
            return existing;
        }

        return new MaskingServiceLogger(logger, masker);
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
        _innerLogger?.LogError(_masker.Mask(message), SanitizeException(exception));
    }

    private Exception? SanitizeException(Exception? exception)
    {
        if (exception == null)
        {
            return null;
        }

        // Exception.ToString() includes the message, inner exceptions, and stack trace.
        string fullText = exception.ToString();
        if (!_masker.ContainsSecret(fullText))
        {
            return exception;
        }

        return new SecretRedactedException(exception.GetType().FullName ?? exception.GetType().Name, _masker.Mask(fullText));
    }
}

/// <summary>
/// Replacement exception emitted by <see cref="MaskingServiceLogger"/> when an exception's text
/// contains a registered secret value. Carries only the masked representation of the original
/// exception, never the original exception object or its plaintext secret content.
/// </summary>
public sealed class SecretRedactedException : Exception
{
    public SecretRedactedException(string originalExceptionType, string redactedDetails)
        : base($"An exception of type '{originalExceptionType}' was redacted because it contained secret values. Details: {redactedDetails}")
    {
        OriginalExceptionType = originalExceptionType;
    }

    /// <summary>
    /// Gets the full CLR type name of the original (redacted) exception.
    /// </summary>
    public string OriginalExceptionType { get; }
}
