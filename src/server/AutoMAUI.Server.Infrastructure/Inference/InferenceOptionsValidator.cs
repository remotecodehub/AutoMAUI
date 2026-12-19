using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Validates <see cref="InferenceOptions"/> at application startup so invalid optional inference settings fail explicitly.
/// </summary>
internal sealed class InferenceOptionsValidator : IValidateOptions<InferenceOptions>
{
    /// <summary>
    /// Validates provider selection, endpoint URI syntax, and model identifier rules.
    /// </summary>
    /// <param name="name">The options instance name.</param>
    /// <param name="options">The options instance to validate.</param>
    /// <returns>A <see cref="ValidateOptionsResult"/> indicating success or validation failures.</returns>
    public ValidateOptionsResult Validate(string? name, InferenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var provider = (options.Provider ?? string.Empty).Trim();

        if (string.Equals(provider, InferenceOptions.DisabledProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Success;
        }

        if (!string.Equals(provider, InferenceOptions.OpenAiCompatibleHttpProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Fail(
                $"Inference:Provider '{options.Provider}' is not recognized. Supported values are '{InferenceOptions.DisabledProvider}' and '{InferenceOptions.OpenAiCompatibleHttpProvider}'.");
        }

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Endpoint) ||
            !Uri.TryCreate(options.Endpoint.Trim(), UriKind.Absolute, out var endpointUri) ||
            (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("Inference:Endpoint must be a valid absolute HTTP or HTTPS URI when OpenAiCompatibleHttp provider is enabled.");
        }
        else if (!string.IsNullOrEmpty(endpointUri.UserInfo))
        {
            errors.Add("Inference:Endpoint must not embed credentials in the URI; use Inference:ApiKey via configuration or secrets.");
        }

        if (string.IsNullOrWhiteSpace(options.ModelId))
        {
            errors.Add("Inference:ModelId is required when OpenAiCompatibleHttp provider is enabled.");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
