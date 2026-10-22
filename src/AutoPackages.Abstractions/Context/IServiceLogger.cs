namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Service-facing logging abstraction for emitting structured diagnostic messages during action execution.
/// </summary>
public interface IServiceLogger
{
    /// <summary>
    /// Writes a debug-level log message.
    /// </summary>
    void LogDebug(string message);

    /// <summary>
    /// Writes an informational log message.
    /// </summary>
    void LogInfo(string message);

    /// <summary>
    /// Writes a warning log message.
    /// </summary>
    void LogWarning(string message);

    /// <summary>
    /// Writes an error log message with an optional exception.
    /// </summary>
    void LogError(string message, Exception? exception = null);
}

