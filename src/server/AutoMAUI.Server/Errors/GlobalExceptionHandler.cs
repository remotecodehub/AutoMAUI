using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Errors;

/// <summary>
/// Handles unhandled exceptions across the HTTP pipeline and writes RFC 9457 Problem Details responses.
/// </summary>
/// <param name="problemDetailsService">The ASP.NET Core Problem Details writer.</param>
/// <param name="environment">The current hosting environment.</param>
/// <param name="logger">The structured logger for exception diagnostics.</param>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// Attempts to handle the given exception and emit a safe HTTP response.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="exception">The unhandled exception.</param>
    /// <param name="cancellationToken">A token that cancels error response writing.</param>
    /// <returns><see langword="true"/> when the exception was handled; otherwise <see langword="false"/>.</returns>
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (exception is OperationCanceledException &&
            (httpContext.RequestAborted.IsCancellationRequested || cancellationToken.IsCancellationRequested))
        {
            logger.LogInformation(
                "Request {Method} {Path} was canceled by the client. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value,
                traceId);

            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            }

            return true;
        }

        if (httpContext.Response.HasStarted)
        {
            logger.LogWarning(
                exception,
                "Response already started before exception handling for {Method} {Path}. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value,
                traceId);

            return false;
        }

        var (statusCode, title, detail) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "Unhandled exception for {Method} {Path} with status {StatusCode}. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value,
                statusCode,
                traceId);
        }
        else
        {
            logger.LogWarning(
                exception,
                "Request error for {Method} {Path} with status {StatusCode}. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value,
                statusCode,
                traceId);
        }

        httpContext.Response.StatusCode = statusCode;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }

    /// <summary>
    /// Maps an exception to an HTTP status code, title, and environment-appropriate detail message.
    /// </summary>
    /// <param name="exception">The exception to classify.</param>
    /// <returns>The mapped HTTP status code, title, and optional detail message.</returns>
    private (int StatusCode, string Title, string? Detail) MapException(Exception exception)
    {
        if (exception is BadHttpRequestException badHttpRequestException)
        {
            var detail = environment.IsDevelopment()
                ? badHttpRequestException.Message
                : "The request could not be processed.";

            return (badHttpRequestException.StatusCode, "Bad Request", detail);
        }

        return (
            StatusCodes.Status500InternalServerError,
            "An unexpected error occurred.",
            environment.IsDevelopment() ? exception.Message : null);
    }
}
