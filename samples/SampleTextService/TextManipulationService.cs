using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;

[assembly: AutoSharpService("text-service", DisplayName = "Text Processing Service", Version = "1.0.0")]

namespace SampleTextService;

/// <summary>
/// Sample text processing service plugin demonstrating external consumption of <see cref="AutoPackages.Abstractions"/>.
/// Provides actions for casing, reversing, and formatting text strings.
/// </summary>
[AutoSharpService("text-service", DisplayName = "Text Processing Service", Description = "Provides text manipulation and transformation actions.", Version = "1.0.0", Capabilities = new[] { "text-transform" })]
[AutoSharpCapability("text-transform", DisplayName = "Text Transformation", Description = "Provides string transformation, casing, and formatting.")]
public class TextManipulationService : IAutoSharpService
{
    /// <summary>
    /// Gets or sets an optional default prefix prepended to transformed text.
    /// </summary>
    [AutoSharpProperty("prefix", DisplayName = "Output Prefix", Description = "Optional prefix prepended to all output strings.")]
    public string Prefix { get; set; } = string.Empty;

    /// <summary>
    /// Converts input text to uppercase.
    /// </summary>
    /// <param name="text">The string to convert.</param>
    /// <param name="context">Injected runtime execution context.</param>
    /// <returns>The uppercase string.</returns>
    [AutoSharpAction("to-upper", DisplayName = "To Uppercase", Description = "Converts the given text to uppercase.", RequiredCapabilities = new[] { "text-transform" })]
    [return: AutoSharpOutput("result", DisplayName = "Uppercase Text", Description = "The converted uppercase string.")]
    public string ToUpper(
        [AutoSharpParameter("text", DisplayName = "Input Text", Description = "Text to convert.", IsRequired = true)] string text,
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Converting text to uppercase: length {text?.Length ?? 0}");

        if (text == null)
        {
            return ApplyPrefix(string.Empty);
        }

        return ApplyPrefix(text.ToUpperInvariant());
    }

    /// <summary>
    /// Converts input text to lowercase.
    /// </summary>
    /// <param name="text">The string to convert.</param>
    /// <param name="context">Injected runtime execution context.</param>
    /// <returns>The lowercase string.</returns>
    [AutoSharpAction("to-lower", DisplayName = "To Lowercase", Description = "Converts the given text to lowercase.", RequiredCapabilities = new[] { "text-transform" })]
    [return: AutoSharpOutput("result", DisplayName = "Lowercase Text", Description = "The converted lowercase string.")]
    public string ToLower(
        [AutoSharpParameter("text", DisplayName = "Input Text", Description = "Text to convert.", IsRequired = true)] string text,
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Converting text to lowercase: length {text?.Length ?? 0}");

        if (text == null)
        {
            return ApplyPrefix(string.Empty);
        }

        return ApplyPrefix(text.ToLowerInvariant());
    }

    /// <summary>
    /// Reverses the characters in the input text.
    /// </summary>
    /// <param name="text">The string to reverse.</param>
    /// <param name="context">Injected runtime execution context.</param>
    /// <returns>The reversed string.</returns>
    [AutoSharpAction("reverse", DisplayName = "Reverse Text", Description = "Reverses the order of characters in the text.", RequiredCapabilities = new[] { "text-transform" })]
    [return: AutoSharpOutput("result", DisplayName = "Reversed Text", Description = "The reversed string.")]
    public string Reverse(
        [AutoSharpParameter("text", DisplayName = "Input Text", Description = "Text to reverse.", IsRequired = true)] string text,
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Reversing text: length {text?.Length ?? 0}");

        if (string.IsNullOrEmpty(text))
        {
            return ApplyPrefix(text ?? string.Empty);
        }

        var charArray = text.ToCharArray();
        Array.Reverse(charArray);
        return ApplyPrefix(new string(charArray));
    }

    /// <summary>
    /// Formats a personalized greeting message.
    /// </summary>
    /// <param name="name">The name of the recipient.</param>
    /// <param name="greeting">The greeting phrase (defaults to 'Hello').</param>
    /// <param name="context">Injected runtime execution context.</param>
    /// <returns>The formatted greeting.</returns>
    [AutoSharpAction("format-greeting", DisplayName = "Format Greeting", Description = "Formats a personalized greeting message.")]
    [return: AutoSharpOutput("result", DisplayName = "Greeting Message", Description = "The formatted greeting text.")]
    public string FormatGreeting(
        [AutoSharpParameter("name", DisplayName = "Recipient Name", Description = "Name of the recipient.", IsRequired = true)] string name,
        [AutoSharpParameter("greeting", DisplayName = "Greeting Phrase", Description = "Greeting to use.", IsRequired = false, DefaultValue = "Hello")] string greeting = "Hello",
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Formatting greeting for {name}");
        return ApplyPrefix($"{greeting}, {name}!");
    }

    private string ApplyPrefix(string value) =>
        string.IsNullOrEmpty(Prefix) ? value : $"{Prefix}: {value}";
}

