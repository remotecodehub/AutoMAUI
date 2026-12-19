using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Validates <see cref="HttpActivityOptions"/> security policy invariants at application startup.
/// </summary>
internal sealed class HttpActivityOptionsValidator : IValidateOptions<HttpActivityOptions>
{
    /// <summary>
    /// Validates host allowlist entries, header allowlist safety, and timeout bounds.
    /// </summary>
    /// <param name="name">The options instance name.</param>
    /// <param name="options">The options instance to validate.</param>
    /// <returns>A <see cref="ValidateOptionsResult"/> indicating success or failure.</returns>
    public ValidateOptionsResult Validate(string? name, HttpActivityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        if (options.DefaultTimeoutSeconds > options.MaxTimeoutSeconds)
        {
            errors.Add("Automation:Http:DefaultTimeoutSeconds must be less than or equal to MaxTimeoutSeconds.");
        }

        if (options.AllowedHosts is not null)
        {
            foreach (var host in options.AllowedHosts)
            {
                if (string.IsNullOrWhiteSpace(host) || host.Contains('*') || Uri.CheckHostName(host.Trim()) == UriHostNameType.Unknown)
                {
                    errors.Add($"Automation:Http:AllowedHosts contains an invalid or wildcard host entry '{host}'.");
                }
            }
        }

        if (options.AllowedHeaders is not null)
        {
            foreach (var header in options.AllowedHeaders)
            {
                if (string.IsNullOrWhiteSpace(header))
                {
                    errors.Add("Automation:Http:AllowedHeaders cannot contain empty header names.");
                    continue;
                }

                if (HttpDestinationPolicy.IsForbiddenHeader(header))
                {
                    errors.Add($"Automation:Http:AllowedHeaders cannot permit sensitive or restricted header '{header}'.");
                }
            }
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
