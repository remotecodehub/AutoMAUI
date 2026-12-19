namespace AutoMAUI.Client.Tests;

/// <summary>
/// Deterministic offline <see cref="HttpMessageHandler"/> for testing typed HTTP API clients.
/// </summary>
/// <param name="handler">The delegate producing responses or exceptions for outgoing requests.</param>
internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    /// <summary>
    /// Backing list of captured outgoing requests.
    /// </summary>
    private readonly List<HttpRequestMessage> _requests = [];

    /// <summary>
    /// Gets all requests sent through this handler in invocation order.
    /// </summary>
    public IReadOnlyList<HttpRequestMessage> Requests => _requests;

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        _requests.Add(request);
        return handler(request, cancellationToken);
    }
}
