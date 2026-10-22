using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Exception thrown when an operation fails because an automation package violated structural, security, or format requirements.
/// </summary>
public sealed class PackageValidationException : Exception
{
    public PackageValidationResult ValidationResult { get; }

    public PackageValidationException(PackageValidationResult validationResult)
        : base(FormatMessage(validationResult))
    {
        ValidationResult = validationResult;
    }

    public PackageValidationException(string message, PackageValidationResult validationResult)
        : base(message)
    {
        ValidationResult = validationResult;
    }

    private static string FormatMessage(PackageValidationResult result)
    {
        var errors = result.Errors.Select(e => e.ToString()).ToList();
        return $"Automation package validation failed with {errors.Count} error(s):\n" + string.Join("\n", errors);
    }
}

