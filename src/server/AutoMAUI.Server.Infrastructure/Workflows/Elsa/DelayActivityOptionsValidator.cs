using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Validates <see cref="DelayActivityOptions"/> duration bounds at application startup.
/// </summary>
internal sealed class DelayActivityOptionsValidator : IValidateOptions<DelayActivityOptions>
{
    /// <summary>
    /// Validates that minimum delay duration does not exceed maximum delay duration.
    /// </summary>
    /// <param name="name">The options instance name.</param>
    /// <param name="options">The options instance to validate.</param>
    /// <returns>A <see cref="ValidateOptionsResult"/> indicating success or failure.</returns>
    public ValidateOptionsResult Validate(string? name, DelayActivityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.MinDurationMilliseconds > options.MaxDurationMilliseconds
            ? ValidateOptionsResult.Fail("Automation:Delay:MinDurationMilliseconds must be less than or equal to MaxDurationMilliseconds.")
            : ValidateOptionsResult.Success;
    }
}
