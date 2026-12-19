using System.Net;
using System.Text;
using AutoMAUI.Server.Application.Configuration;
using Elsa.Workflows;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Deterministic, policy-bounded Elsa activity for executing outbound HTTP requests without arbitrary network access.
/// </summary>
internal sealed class HttpRequestActivity : Activity
{
    /// <summary>
    /// Named <see cref="IHttpClientFactory"/> client configured with SSRF-safe socket and redirect policies.
    /// </summary>
    internal const string HttpClientName = "AutoMAUI.WorkflowHttp";

    /// <summary>
    /// Request options key used to pass the pre-validated pinned IP address into the socket connect callback.
    /// </summary>
    internal static readonly HttpRequestOptionsKey<IPAddress> ValidatedAddressOptionKey = new("AutoMAUI.ValidatedIpAddress");

    /// <summary>
    /// Gets or sets the workflow step identifier.
    /// </summary>
    public string StepId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the HTTP method (for example, <c>GET</c> or <c>POST</c>).
    /// </summary>
    public string Method { get; set; } = "GET";

    /// <summary>
    /// Gets or sets the target absolute URL.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets validated request headers supplied by the workflow step.
    /// </summary>
    public IReadOnlyDictionary<string, string> RequestHeaders { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets an optional request body template (supports explicit <c>{{key}}</c> step-output placeholders).
    /// </summary>
    public string? RequestBody { get; set; }

    /// <summary>
    /// Gets or sets an optional per-step timeout in seconds.
    /// </summary>
    public int? TimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets an optional output key prefix for downstream step consumption.
    /// </summary>
    public string? OutputKey { get; set; }

    /// <summary>
    /// Executes the bounded HTTP request, revalidating redirect hops, enforcing timeouts and size limits, and storing safe outputs.
    /// </summary>
    /// <param name="context">The Elsa activity execution context.</param>
    /// <returns>A value task representing the asynchronous HTTP activity.</returns>
    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        var options = context.GetRequiredService<IOptions<HttpActivityOptions>>().Value;
        var destinationPolicy = context.GetRequiredService<HttpDestinationPolicy>();
        var httpClientFactory = context.GetRequiredService<IHttpClientFactory>();
        var logger = context.GetRequiredService<ILogger<HttpRequestActivity>>();
        var outputBag = WorkflowStepOutputBag.GetOrCreate(context.WorkflowExecutionContext);

        var effectiveTimeoutSeconds = Math.Min(
            TimeoutSeconds ?? options.DefaultTimeoutSeconds,
            options.MaxTimeoutSeconds);

        using var timeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(effectiveTimeoutSeconds));
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            context.CancellationToken,
            timeoutSource.Token);

        var resolvedBody = string.IsNullOrEmpty(RequestBody)
            ? null
            : outputBag.ResolvePlaceholders(RequestBody);

        if (resolvedBody is not null && Encoding.UTF8.GetByteCount(resolvedBody) > options.MaxRequestBodyBytes)
        {
            throw new WorkflowActivityExecutionException(
                $"HTTP request blocked: request body exceeded maximum allowed size of {options.MaxRequestBodyBytes} bytes.");
        }

        if (!destinationPolicy.TryValidateUri(Url, out var currentUri, out var initialFailure) || currentUri is null)
        {
            throw new WorkflowActivityExecutionException($"HTTP request blocked: {initialFailure}");
        }

        var currentMethod = new HttpMethod(Method.Trim().ToUpperInvariant());
        var client = httpClientFactory.CreateClient(HttpClientName);

        HttpResponseMessage? response = null;
        try
        {
            for (var redirectCount = 0; ; redirectCount++)
            {
                var validatedIp = await destinationPolicy.ValidateAndResolveAsync(currentUri, linkedSource.Token);
                using var request = BuildRequest(currentMethod, currentUri, resolvedBody, destinationPolicy, validatedIp);

                logger.LogInformation(
                    "Executing HTTP step {StepId} ({Method} {Host}{Path}, redirect {RedirectCount}).",
                    StepId,
                    currentMethod.Method,
                    currentUri.Host,
                    currentUri.AbsolutePath,
                    redirectCount);

                try
                {
                    response = await client.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        linkedSource.Token);
                }
                catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !context.CancellationToken.IsCancellationRequested)
                {
                    throw new WorkflowActivityExecutionException(
                        $"HTTP request timed out after {effectiveTimeoutSeconds} second(s).");
                }
                catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (WorkflowActivityExecutionException)
                {
                    throw;
                }
                catch (HttpRequestException exception)
                {
                    throw new WorkflowActivityExecutionException(
                        $"HTTP request failed while contacting '{currentUri.Host}'.",
                        exception);
                }

                if (!IsRedirectStatusCode(response.StatusCode))
                {
                    break;
                }

                if (redirectCount >= options.MaxRedirects)
                {
                    throw new WorkflowActivityExecutionException(
                        $"HTTP request blocked: exceeded maximum redirect limit of {options.MaxRedirects}.");
                }

                var location = response.Headers.Location;
                response.Dispose();
                response = null;

                if (location is null)
                {
                    throw new WorkflowActivityExecutionException(
                        "HTTP request failed: redirect response did not include a Location header.");
                }

                currentUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);

                if (currentMethod != HttpMethod.Get && currentMethod != HttpMethod.Head)
                {
                    currentMethod = HttpMethod.Get;
                    resolvedBody = null;
                }
            }

            if (context.CancellationToken.IsCancellationRequested)
            {
                return;
            }

            var (bodyText, byteCount) = await ReadBoundedBodyAsync(
                response,
                options.MaxResponseBodyBytes,
                linkedSource.Token);

            var statusCode = ((int)response.StatusCode).ToString();
            var isSuccess = response.IsSuccessStatusCode ? "true" : "false";
            var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var bodyLength = byteCount.ToString();

            RecordOutputs(outputBag, StepId, statusCode, isSuccess, contentType, bodyLength, bodyText);
            if (!string.IsNullOrWhiteSpace(OutputKey))
            {
                RecordOutputs(outputBag, OutputKey, statusCode, isSuccess, contentType, bodyLength, bodyText);
            }
        }
        finally
        {
            response?.Dispose();
        }

        await context.CompleteActivityAsync();
    }

    /// <summary>
    /// Constructs a policy-validated <see cref="HttpRequestMessage"/> pinned to the validated IP address.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="uri">The validated destination URI.</param>
    /// <param name="body">The optional UTF-8 request body.</param>
    /// <param name="policy">The HTTP destination and header policy.</param>
    /// <param name="validatedIp">The resolved and validated IP address.</param>
    /// <returns>A configured <see cref="HttpRequestMessage"/>.</returns>
    private HttpRequestMessage BuildRequest(
        HttpMethod method,
        Uri uri,
        string? body,
        HttpDestinationPolicy policy,
        IPAddress validatedIp)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Options.Set(ValidatedAddressOptionKey, validatedIp);

        string? contentType = null;
        foreach (var (name, value) in RequestHeaders)
        {
            if (!policy.TryValidateHeader(name, value, out var headerFailure))
            {
                throw new WorkflowActivityExecutionException($"HTTP request blocked: {headerFailure}");
            }

            if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                contentType = value;
                continue;
            }

            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (body is not null)
        {
            var mediaType = string.IsNullOrWhiteSpace(contentType) ? "application/json" : contentType;
            request.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }

        return request;
    }

    /// <summary>
    /// Reads the HTTP response body incrementally while enforcing the server's maximum response size limit.
    /// </summary>
    /// <param name="response">The HTTP response message.</param>
    /// <param name="maxBytes">The maximum permitted response body size in bytes.</param>
    /// <param name="cancellationToken">A token that cancels stream reading.</param>
    /// <returns>The decoded UTF-8 body string and exact byte count.</returns>
    private static async Task<(string BodyText, int ByteCount)> ReadBoundedBodyAsync(
        HttpResponseMessage response,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is long contentLength && contentLength > maxBytes)
        {
            throw new WorkflowActivityExecutionException(
                $"HTTP request failed: response body exceeded maximum allowed size of {maxBytes} bytes.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var bufferStream = new MemoryStream();
        var chunk = new byte[8192];
        var totalRead = 0;

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > maxBytes)
            {
                throw new WorkflowActivityExecutionException(
                    $"HTTP request failed: response body exceeded maximum allowed size of {maxBytes} bytes.");
            }

            bufferStream.Write(chunk, 0, read);
        }

        var text = Encoding.UTF8.GetString(bufferStream.GetBuffer(), 0, totalRead);
        return (text, totalRead);
    }

    /// <summary>
    /// Records safe HTTP response metadata for persistence and keeps the bounded response body in memory for downstream steps.
    /// </summary>
    /// <param name="bag">The workflow step output bag.</param>
    /// <param name="prefix">The key prefix (step ID or configured output key).</param>
    /// <param name="statusCode">The HTTP status code string.</param>
    /// <param name="isSuccess">Whether the response indicated success.</param>
    /// <param name="contentType">The response media type.</param>
    /// <param name="bodyLength">The response body byte length.</param>
    /// <param name="bodyText">The bounded response body text kept in-memory only.</param>
    private static void RecordOutputs(
        WorkflowStepOutputBag bag,
        string prefix,
        string statusCode,
        string isSuccess,
        string contentType,
        string bodyLength,
        string bodyText)
    {
        bag.Set($"{prefix}.statusCode", statusCode, persist: true);
        bag.Set($"{prefix}.isSuccess", isSuccess, persist: true);
        bag.Set($"{prefix}.contentType", contentType, persist: true);
        bag.Set($"{prefix}.bodyLength", bodyLength, persist: true);
        bag.Set($"{prefix}.body", bodyText, persist: false);
    }

    /// <summary>
    /// Determines whether an HTTP status code represents a redirect response.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <returns><see langword="true"/> for 301, 302, 303, 307, or 308; otherwise <see langword="false"/>.</returns>
    private static bool IsRedirectStatusCode(HttpStatusCode statusCode)
    {
        return statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;
    }
}
