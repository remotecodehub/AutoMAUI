using System.Net;
using System.Text.Json;
using AutoMAUI.Server.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies Problem Details formatting and exception handling behavior.
/// </summary>
public sealed class ProblemDetailsTests
{
    /// <summary>
    /// Ensures unknown routes return HTTP 404 formatted as RFC 9457 Problem Details.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task UnknownRoute_ReturnsNotFoundProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/non-existent-route");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(404, root.GetProperty("status").GetInt32());
        Assert.Equal("/api/non-existent-route", root.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Ensures an unhandled exception thrown inside an endpoint returns HTTP 500 Problem Details without leaking details in Production.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task UnhandledEndpointException_InProduction_ReturnsSafeProblemDetails()
    {
        await using var factory = new TestServerFactory("Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/_test/unhandled-error");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Internal secret failure detail", body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("An unexpected error occurred.", root.GetProperty("title").GetString());
        Assert.Equal("/_test/unhandled-error", root.GetProperty("instance").GetString());
        Assert.False(root.TryGetProperty("detail", out _));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Ensures unhandled exceptions in Production return HTTP 500 Problem Details without leaking internal details.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GlobalExceptionHandler_InProduction_HidesInternalExceptionDetails()
    {
        await using var factory = new TestServerFactory("Production");
        using var scope = factory.Services.CreateScope();

        var handler = CreateHandler(scope.ServiceProvider);
        var context = CreateHttpContext(scope.ServiceProvider, "/api/fail");

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("Sensitive internal database string"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType?.Split(';')[0]);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        var root = document.RootElement;

        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("An unexpected error occurred.", root.GetProperty("title").GetString());
        Assert.False(root.TryGetProperty("detail", out _));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }

    /// <summary>
    /// Ensures unhandled exceptions in Development include diagnostic detail in Problem Details.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GlobalExceptionHandler_InDevelopment_IncludesExceptionMessage()
    {
        await using var factory = new TestServerFactory("Development");
        using var scope = factory.Services.CreateScope();

        var handler = CreateHandler(scope.ServiceProvider);
        var context = CreateHttpContext(scope.ServiceProvider, "/api/fail");

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("Diagnostic message for development"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        var root = document.RootElement;

        Assert.Equal("Diagnostic message for development", root.GetProperty("detail").GetString());
    }

    /// <summary>
    /// Ensures bad HTTP requests map to HTTP 400 Problem Details without exposing internal messages in Production.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GlobalExceptionHandler_BadHttpRequestException_ReturnsBadRequestProblemDetails()
    {
        await using var factory = new TestServerFactory("Production");
        using var scope = factory.Services.CreateScope();

        var handler = CreateHandler(scope.ServiceProvider);
        var context = CreateHttpContext(scope.ServiceProvider, "/api/malformed");

        var handled = await handler.TryHandleAsync(
            context,
            new BadHttpRequestException("Malformed payload detail"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        var root = document.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal("Bad Request", root.GetProperty("title").GetString());
        Assert.Equal("The request could not be processed.", root.GetProperty("detail").GetString());
    }

    /// <summary>
    /// Ensures client-aborted cancellations are handled cleanly with HTTP 499 and no error payload.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GlobalExceptionHandler_ClientDisconnection_SetsClientClosedRequestStatus()
    {
        await using var factory = new TestServerFactory("Production");
        using var scope = factory.Services.CreateScope();

        var handler = CreateHandler(scope.ServiceProvider);
        var context = CreateHttpContext(scope.ServiceProvider, "/api/canceled");
        using var abortSource = new CancellationTokenSource();
        abortSource.Cancel();
        context.RequestAborted = abortSource.Token;

        var handled = await handler.TryHandleAsync(
            context,
            new OperationCanceledException(abortSource.Token),
            abortSource.Token);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    /// <summary>
    /// Creates a <see cref="GlobalExceptionHandler"/> using services from the test host.
    /// </summary>
    /// <param name="services">The scoped service provider.</param>
    /// <returns>A configured <see cref="GlobalExceptionHandler"/> instance.</returns>
    private static GlobalExceptionHandler CreateHandler(IServiceProvider services)
    {
        var problemDetailsService = services.GetRequiredService<IProblemDetailsService>();
        var environment = services.GetRequiredService<IHostEnvironment>();

        return new GlobalExceptionHandler(
            problemDetailsService,
            environment,
            NullLogger<GlobalExceptionHandler>.Instance);
    }

    /// <summary>
    /// Creates an in-memory <see cref="DefaultHttpContext"/> ready to capture response bodies.
    /// </summary>
    /// <param name="services">The scoped service provider.</param>
    /// <param name="path">The request path.</param>
    /// <returns>A configured <see cref="DefaultHttpContext"/> instance.</returns>
    private static DefaultHttpContext CreateHttpContext(IServiceProvider services, string path)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = services
        };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Request.Headers.Accept = "application/problem+json";
        context.Response.Body = new MemoryStream();

        return context;
    }
}
