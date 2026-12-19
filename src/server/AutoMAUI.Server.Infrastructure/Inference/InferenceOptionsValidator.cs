using System.ComponentModel.DataAnnotations;
using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Validates <see cref="InferenceOptions"/> at application startup so invalid optional inference settings fail explicitly.
/// </summary>
internal sealed class InferenceOptionsValidator : IValidateOptions<InferenceOptions>
{
    /// <summary>
    /// Validates provider selection, HTTP endpoint rules, and embedded GGUF option bounds.
    /// </summary>
    /// <param name="name">The options instance name.</param>
    /// <param name="options">The options instance to validate.</param>
    /// <returns>A <see cref="ValidateOptionsResult"/> indicating success or validation failures.</returns>
    public ValidateOptionsResult Validate(string? name, InferenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Enabled == false)
        {
            return ValidateOptionsResult.Success;
        }

        var provider = (options.Provider ?? string.Empty).Trim();

        if (string.Equals(provider, InferenceOptions.DisabledProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Success;
        }

        if (string.Equals(provider, InferenceOptions.OpenAiCompatibleHttpProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOpenAiCompatibleHttp(options);
        }

        if (string.Equals(provider, InferenceOptions.EmbeddedLlamaSharpProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateEmbeddedLlamaSharp(options);
        }

        return ValidateOptionsResult.Fail(
            $"Inference:Provider '{options.Provider}' is not recognized. Supported values are '{InferenceOptions.DisabledProvider}', '{InferenceOptions.OpenAiCompatibleHttpProvider}', and '{InferenceOptions.EmbeddedLlamaSharpProvider}'.");
    }

    /// <summary>
    /// Validates endpoint URI and model identifier requirements for the OpenAI-compatible HTTP provider.
    /// </summary>
    /// <param name="options">The inference options to validate.</param>
    /// <returns>The validation result.</returns>
    private static ValidateOptionsResult ValidateOpenAiCompatibleHttp(InferenceOptions options)
    {
        // When OpenAiCompatibleHttp is not explicitly enabled (Enabled != true) and no endpoint is configured,
        // treat inference as NotConfigured instead of failing server startup.
        if (options.Enabled != true && string.IsNullOrWhiteSpace(options.Endpoint))
        {
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Endpoint) ||
            !Uri.TryCreate(options.Endpoint.Trim(), UriKind.Absolute, out var endpointUri) ||
            (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("Inference:Endpoint must be a valid absolute HTTP or HTTPS URI when OpenAiCompatibleHttp provider is enabled.");
        }
        else
        {
            if (!string.IsNullOrEmpty(endpointUri.UserInfo))
            {
                errors.Add("Inference:Endpoint must not embed credentials in the URI; use Inference:ApiKey via configuration or secrets.");
            }

            if (options.RequireHttpsForRemoteEndpoints &&
                !endpointUri.IsLoopback &&
                !string.Equals(endpointUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add("Inference:Endpoint must use HTTPS for non-loopback remote endpoints (such as public Colab tunnels).");
            }
        }

        if (string.IsNullOrWhiteSpace(options.ModelId))
        {
            errors.Add("Inference:ModelId is required when OpenAiCompatibleHttp provider is enabled.");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }

    /// <summary>
    /// Validates embedded GGUF model path presence and numeric parameter ranges.
    /// </summary>
    /// <param name="options">The inference options to validate.</param>
    /// <returns>The validation result.</returns>
    private static ValidateOptionsResult ValidateEmbeddedLlamaSharp(InferenceOptions options)
    {
        var embedded = options.Embedded ?? new EmbeddedGgufOptions();
        if (options.Enabled != true && string.IsNullOrWhiteSpace(embedded.ModelPath))
        {
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(embedded.ModelPath))
        {
            errors.Add("Inference:Embedded:ModelPath is required when EmbeddedLlamaSharp provider is enabled.");
        }

        var backend = (embedded.Backend ?? string.Empty).Trim();
        if (!string.Equals(backend, EmbeddedGgufOptions.CpuBackend, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(backend, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(backend, EmbeddedGgufOptions.VulkanBackend, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(
                $"Inference:Embedded:Backend '{embedded.Backend}' is not recognized. Supported values are '{EmbeddedGgufOptions.CpuBackend}', '{EmbeddedGgufOptions.Cuda12Backend}', and '{EmbeddedGgufOptions.VulkanBackend}'.");
        }

        var validationResults = new List<ValidationResult>();
        var context = new ValidationContext(embedded);
        if (!Validator.TryValidateObject(embedded, context, validationResults, validateAllProperties: true))
        {
            foreach (var result in validationResults)
            {
                if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                {
                    errors.Add($"Inference:Embedded: {result.ErrorMessage}");
                }
            }
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
