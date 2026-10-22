using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;

[assembly: AutoSharpService("starter-service", DisplayName = "Starter Service Plugin", Version = "1.0.0")]

namespace AutoPackages.ServiceStarter;

/// <summary>
/// Starter service plugin implementation demonstrating public contracts,
/// capabilities, action nodes, configurable properties, and execution context usage.
/// </summary>
[AutoSharpService("starter-service", DisplayName = "Starter Service", Description = "Demonstration service plugin for AutoSharp and AutoMAUI.", Version = "1.0.0", Capabilities = new[] { "utility" })]
[AutoSharpCapability("utility", DisplayName = "Utility Processing", Description = "Basic utility actions and data manipulation.")]
public class StarterService : IAutoSharpService
{
    /// <summary>
    /// Gets or sets an optional prefix prepended to echo outputs.
    /// </summary>
    [AutoSharpProperty("prefix", DisplayName = "Echo Prefix", Description = "Optional prefix prepended to echo outputs.")]
    public string Prefix { get; set; } = string.Empty;

    /// <summary>
    /// Action node that echoes the specified input message.
    /// </summary>
    /// <param name="message">The message to echo.</param>
    /// <param name="context">Injected execution context supplied by AutoSharp.</param>
    /// <returns>The formatted echo message.</returns>
    [AutoSharpAction("echo", DisplayName = "Echo Message", Description = "Echoes the input message back with the configured prefix.")]
    [return: AutoSharpOutput("result", DisplayName = "Echo Result", Description = "The echoed message string.")]
    public string Echo(
        [AutoSharpParameter("message", DisplayName = "Input Message", Description = "Message to echo.", IsRequired = true)] string message,
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Echoing message: {message}");

        if (context != null && context.CancellationToken.IsCancellationRequested)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
        }

        var prefix = !string.IsNullOrEmpty(Prefix) ? $"{Prefix}: " : string.Empty;
        return $"{prefix}{message}";
    }
}

