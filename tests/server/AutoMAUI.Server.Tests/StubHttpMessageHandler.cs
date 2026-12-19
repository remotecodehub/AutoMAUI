namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic <see cref="HttpMessageHandler"/> test double for controlled HTTP activity scenarios.
/// </summary>
/// <param name="handler">Delegate returning a controlled <see cref="HttpResponseMessage"/>.</param>
internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    /// <summary>
    /// Invokes the configured test delegate for an outgoing HTTP request.
    /// </summary>
    /// <param name="request">The outgoing HTTP request message.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The simulated HTTP response.</returns>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return handler(request, cancellationToken);
    }
}
