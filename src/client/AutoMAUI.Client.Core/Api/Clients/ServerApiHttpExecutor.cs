using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Api.Serialization;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Centralizes HTTP request execution, timeout enforcement, cancellation propagation,
/// JSON serialization, and RFC 9457 error normalization for AutoMAUI Server API clients.
/// </summary>
internal static class ServerApiHttpExecutor
{
    /// <summary>
    /// Sends an HTTP request without a body and deserializes a JSON response payload.
    /// </summary>
    /// <typeparam name="TResponse">The expected response DTO type.</typeparam>
    /// <param name="httpClient">The configured typed <see cref="HttpClient"/>.</param>
    /// <param name="options">The server API options governing base address validation and timeouts.</param>
    /// <param name="method">The HTTP method to send.</param>
    /// <param name="relativeUri">The relative endpoint path.</param>
    /// <param name="timeout">The per-request timeout duration.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the deserialized response or a structured error.</returns>
    public static Task<ApiResult<TResponse>> SendAsync<TResponse>(
        HttpClient httpClient,
        ServerApiOptions options,
        HttpMethod method,
        string relativeUri,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? extraHeaders = null)
    {
        return SendCoreAsync<object, TResponse>(
            httpClient,
            options,
            method,
            relativeUri,
            requestBody: null,
            hasBody: false,
            timeout,
            extraHeaders,
            cancellationToken);
    }

    /// <summary>
    /// Sends an HTTP request with a JSON payload and deserializes a JSON response payload.
    /// </summary>
    /// <typeparam name="TRequest">The request DTO type.</typeparam>
    /// <typeparam name="TResponse">The expected response DTO type.</typeparam>
    /// <param name="httpClient">The configured typed <see cref="HttpClient"/>.</param>
    /// <param name="options">The server API options governing base address validation and timeouts.</param>
    /// <param name="method">The HTTP method to send.</param>
    /// <param name="relativeUri">The relative endpoint path.</param>
    /// <param name="requestBody">The JSON request body.</param>
    /// <param name="timeout">The per-request timeout duration.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <param name="extraHeaders">Optional per-request HTTP headers.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the deserialized response or a structured error.</returns>
    public static Task<ApiResult<TResponse>> SendJsonAsync<TRequest, TResponse>(
        HttpClient httpClient,
        ServerApiOptions options,
        HttpMethod method,
        string relativeUri,
        TRequest requestBody,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? extraHeaders = null)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        return SendCoreAsync<TRequest, TResponse>(
            httpClient,
            options,
            method,
            relativeUri,
            requestBody,
            hasBody: true,
            timeout,
            extraHeaders,
            cancellationToken);
    }

    /// <summary>
    /// Sends an HTTP request that returns no response body (for example, <c>204 No Content</c>)
    /// while preserving centralized timeout, cancellation, and error normalization.
    /// </summary>
    /// <param name="httpClient">The configured typed <see cref="HttpClient"/>.</param>
    /// <param name="options">The server API options governing base address validation and timeouts.</param>
    /// <param name="method">The HTTP method to send.</param>
    /// <param name="relativeUri">The relative endpoint path.</param>
    /// <param name="timeout">The per-request timeout duration.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <param name="extraHeaders">Optional per-request HTTP headers.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing <see langword="true"/> on success or a structured error.</returns>
    public static async Task<ApiResult<bool>> SendNoContentAsync(
        HttpClient httpClient,
        ServerApiOptions options,
        HttpMethod method,
        string relativeUri,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? extraHeaders = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeUri);

        if (cancellationToken.IsCancellationRequested)
        {
            return ApiResult<bool>.Failure(new ApiError(ApiErrorKind.Canceled, "The request was canceled."));
        }

        if (!TryResolveRequestUri(httpClient, options, relativeUri, out var requestUri, out var configError))
        {
            return ApiResult<bool>.Failure(new ApiError(ApiErrorKind.ConfigurationInvalid, configError!));
        }

        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (extraHeaders is not null)
        {
            foreach (var (name, value) in extraHeaders)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                var error = await BuildHttpErrorAsync(response, timeoutCts.Token);
                return ApiResult<bool>.Failure(error);
            }

            return ApiResult<bool>.Success(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ApiResult<bool>.Failure(new ApiError(ApiErrorKind.Canceled, "The request was canceled."));
        }
        catch (OperationCanceledException)
        {
            return ApiResult<bool>.Failure(new ApiError(
                ApiErrorKind.Timeout,
                $"The request timed out after {(int)Math.Ceiling(timeout.TotalSeconds)} seconds."));
        }
        catch (HttpRequestException ex)
        {
            return ApiResult<bool>.Failure(ClassifyHttpRequestException(ex));
        }
    }

    /// <summary>
    /// Executes an HTTP request with timeout/cancellation handling and consistent error normalization.
    /// </summary>
    /// <typeparam name="TRequest">The optional request payload type.</typeparam>
    /// <typeparam name="TResponse">The expected response payload type.</typeparam>
    /// <param name="httpClient">The typed HTTP client.</param>
    /// <param name="options">The server API options.</param>
    /// <param name="method">The HTTP verb.</param>
    /// <param name="relativeUri">The relative endpoint path.</param>
    /// <param name="requestBody">The optional request body.</param>
    /// <param name="hasBody">Whether to serialize <paramref name="requestBody"/> as JSON content.</param>
    /// <param name="timeout">The effective per-request timeout.</param>
    /// <param name="cancellationToken">The caller cancellation token.</param>
    /// <returns>The typed <see cref="ApiResult{T}"/>.</returns>
    private static async Task<ApiResult<TResponse>> SendCoreAsync<TRequest, TResponse>(
        HttpClient httpClient,
        ServerApiOptions options,
        HttpMethod method,
        string relativeUri,
        TRequest? requestBody,
        bool hasBody,
        TimeSpan timeout,
        IReadOnlyDictionary<string, string>? extraHeaders,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeUri);

        if (cancellationToken.IsCancellationRequested)
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(ApiErrorKind.Canceled, "The request was canceled."));
        }

        if (!TryResolveRequestUri(httpClient, options, relativeUri, out var requestUri, out var configError))
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(ApiErrorKind.ConfigurationInvalid, configError!));
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (extraHeaders is not null)
        {
            foreach (var (name, value) in extraHeaders)
            {
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrEmpty(value))
                {
                    request.Headers.TryAddWithoutValidation(name, value);
                }
            }
        }

        if (hasBody)
        {
            request.Content = JsonContent.Create(requestBody, options: ServerApiJson.DefaultOptions);
        }

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                var error = await BuildHttpErrorAsync(response, timeoutCts.Token);
                return ApiResult<TResponse>.Failure(error);
            }

            if (response.Content is null)
            {
                return ApiResult<TResponse>.Failure(
                    new ApiError(
                        ApiErrorKind.InvalidResponse,
                        "The server returned an empty response payload.",
                        (int)response.StatusCode));
            }

            var payload = await response.Content.ReadFromJsonAsync<TResponse>(
                ServerApiJson.DefaultOptions,
                timeoutCts.Token);

            if (payload is null)
            {
                return ApiResult<TResponse>.Failure(
                    new ApiError(
                        ApiErrorKind.InvalidResponse,
                        "The server returned an empty or unreadable JSON payload.",
                        (int)response.StatusCode));
            }

            return ApiResult<TResponse>.Success(payload);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(ApiErrorKind.Canceled, "The request was canceled."));
        }
        catch (OperationCanceledException)
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(
                    ApiErrorKind.Timeout,
                    $"The request timed out after {(int)Math.Ceiling(timeout.TotalSeconds)} seconds."));
        }
        catch (HttpRequestException ex)
        {
            return ApiResult<TResponse>.Failure(ClassifyHttpRequestException(ex));
        }
        catch (JsonException)
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(
                    ApiErrorKind.InvalidResponse,
                    "The server returned a response that could not be parsed."));
        }
        catch (NotSupportedException)
        {
            return ApiResult<TResponse>.Failure(
                new ApiError(
                    ApiErrorKind.InvalidResponse,
                    "The server returned an unsupported response content type."));
        }
    }

    /// <summary>
    /// Resolves and validates the target request <see cref="Uri"/> from the configured base address.
    /// </summary>
    /// <param name="httpClient">The HTTP client instance.</param>
    /// <param name="options">The server API options.</param>
    /// <param name="relativeUri">The relative route.</param>
    /// <param name="requestUri">The resolved absolute request URI when valid.</param>
    /// <param name="validationError">A safe configuration error message when invalid.</param>
    /// <returns><see langword="true"/> when the request URI was resolved; otherwise <see langword="false"/>.</returns>
    private static bool TryResolveRequestUri(
        HttpClient httpClient,
        ServerApiOptions options,
        string relativeUri,
        out Uri? requestUri,
        out string? validationError)
    {
        requestUri = null;
        validationError = null;

        Uri? baseUri = null;
        if (options.TryGetValidatedBaseUri(out var configuredBaseUri, out var optionsError))
        {
            baseUri = configuredBaseUri;
        }
        else if (httpClient.BaseAddress is not null && httpClient.BaseAddress.IsAbsoluteUri)
        {
            if (!string.IsNullOrEmpty(httpClient.BaseAddress.UserInfo))
            {
                validationError = "The configured AutoMAUI Server address must not contain embedded credentials.";
                return false;
            }

            var normalized = httpClient.BaseAddress.AbsoluteUri.EndsWith('/')
                ? httpClient.BaseAddress.AbsoluteUri
                : $"{httpClient.BaseAddress.AbsoluteUri}/";
            baseUri = new Uri(normalized, UriKind.Absolute);
        }
        else
        {
            validationError = optionsError ?? "No AutoMAUI Server address is configured for this environment.";
            return false;
        }

        var trimmedRelative = relativeUri.TrimStart('/');
        requestUri = new Uri(baseUri!, trimmedRelative);
        return true;
    }

    /// <summary>
    /// Maps a non-success <see cref="HttpResponseMessage"/> to a safe, structured <see cref="ApiError"/>.
    /// </summary>
    /// <param name="response">The failed HTTP response.</param>
    /// <param name="cancellationToken">A token that cancels reading the error body.</param>
    /// <returns>A normalized <see cref="ApiError"/>.</returns>
    private static async Task<ApiError> BuildHttpErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var statusCode = (int)response.StatusCode;
        var problem = await TryReadProblemDetailsAsync(response, cancellationToken);

        var kind = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => ApiErrorKind.Validation,
            HttpStatusCode.Unauthorized => ApiErrorKind.Unauthorized,
            HttpStatusCode.Forbidden => ApiErrorKind.Forbidden,
            HttpStatusCode.NotFound => ApiErrorKind.NotFound,
            HttpStatusCode.Conflict => ApiErrorKind.Conflict,
            HttpStatusCode.RequestTimeout => ApiErrorKind.Timeout,
            HttpStatusCode.ServiceUnavailable => ApiErrorKind.ServiceUnavailable,
            >= HttpStatusCode.InternalServerError => ApiErrorKind.ServerError,
            _ => ApiErrorKind.Unexpected
        };

        var userMessage = ResolveSafeUserMessage(kind, statusCode, problem);
        IReadOnlyDictionary<string, string[]>? validationErrors = problem?.Errors is { Count: > 0 }
            ? problem.Errors
            : null;

        return new ApiError(
            Kind: kind,
            UserMessage: userMessage,
            StatusCode: statusCode,
            ProblemDetails: problem,
            ValidationErrors: validationErrors,
            TraceId: problem?.TraceId);
    }

    /// <summary>
    /// Attempts to deserialize RFC 9457 Problem Details from a non-success response without throwing.
    /// </summary>
    /// <param name="response">The HTTP response message.</param>
    /// <param name="cancellationToken">A token that cancels reading the body.</param>
    /// <returns>The parsed <see cref="ApiProblemDetails"/>, or <see langword="null"/> if unavailable.</returns>
    private static async Task<ApiProblemDetails?> TryReadProblemDetailsAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content is null)
        {
            return null;
        }

        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var parsed = JsonSerializer.Deserialize<ApiProblemDetails>(raw, ServerApiJson.DefaultOptions);
            if (parsed is null)
            {
                return null;
            }

            // Ignore JSON objects that carry no Problem Details fields (for example, raw health check JSON on HTTP 503).
            if (parsed.Title is null && parsed.Detail is null && parsed.Status is null && parsed.Errors is null)
            {
                return null;
            }

            return parsed;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Produces a safe, en-US user-facing message for an HTTP status code and optional Problem Details.
    /// </summary>
    /// <param name="kind">The normalized error category.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="problem">Optional parsed Problem Details.</param>
    /// <returns>A safe message suitable for UI display.</returns>
    private static string ResolveSafeUserMessage(
        ApiErrorKind kind,
        int statusCode,
        ApiProblemDetails? problem)
    {
        // For 5xx errors, never surface raw server exception details directly to the UI.
        if (kind is ApiErrorKind.ServerError)
        {
            return !string.IsNullOrWhiteSpace(problem?.Title)
                ? problem.Title
                : $"The server encountered an internal error (HTTP {statusCode}).";
        }

        if (!string.IsNullOrWhiteSpace(problem?.Detail))
        {
            return problem.Detail;
        }

        if (!string.IsNullOrWhiteSpace(problem?.Title))
        {
            return problem.Title;
        }

        return kind switch
        {
            ApiErrorKind.Validation => "The request contained one or more validation errors.",
            ApiErrorKind.Unauthorized => "Authentication is required to access the AutoMAUI Server.",
            ApiErrorKind.Forbidden => "You do not have permission to perform this action on the AutoMAUI Server.",
            ApiErrorKind.NotFound => "The requested resource was not found on the AutoMAUI Server.",
            ApiErrorKind.Conflict => "The request conflicted with the current server state.",
            ApiErrorKind.Timeout => "The server timed out while processing the request.",
            ApiErrorKind.ServiceUnavailable => "The AutoMAUI Server is currently unavailable or not ready.",
            _ => $"The AutoMAUI Server returned an unexpected error (HTTP {statusCode})."
        };
    }

    /// <summary>
    /// Classifies an <see cref="HttpRequestException"/> into a safe network or connection-refused error.
    /// </summary>
    /// <param name="exception">The thrown HTTP transport exception.</param>
    /// <returns>A safe <see cref="ApiError"/>.</returns>
    private static ApiError ClassifyHttpRequestException(HttpRequestException exception)
    {
        if (exception.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            return new ApiError(
                ApiErrorKind.ConnectionRefused,
                "The AutoMAUI Server refused the connection. Verify that the server is running and reachable.");
        }

        if (exception.HttpRequestError is HttpRequestError.ConnectionError &&
            exception.Message.Contains("refused", StringComparison.OrdinalIgnoreCase))
        {
            return new ApiError(
                ApiErrorKind.ConnectionRefused,
                "The AutoMAUI Server refused the connection. Verify that the server is running and reachable.");
        }

        return new ApiError(
            ApiErrorKind.NetworkUnavailable,
            "Unable to reach the AutoMAUI Server. Check your network connection and server address.");
    }
}
