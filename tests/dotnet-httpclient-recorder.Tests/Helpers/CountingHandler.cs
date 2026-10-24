using System.Net;

namespace HttpClientRecorder.Tests.Helpers;

/// <summary>
/// Test double for an inner handler. Counts the requests that reach it and answers each one with the configured responder.
/// </summary>
public sealed class CountingHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    private int _callCount;

    /// <summary>
    /// Creates a handler. Without a responder, every request gets an empty <c>200 OK</c>.
    /// </summary>
    /// <param name="responder">Produces the response for each request that reaches the handler.</param>
    public CountingHandler(Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
    {
        _responder = responder ?? (_ => new HttpResponseMessage(HttpStatusCode.OK));
    }

    /// <summary>
    /// Number of requests that reached this handler.
    /// </summary>
    public int CallCount => Volatile.Read(ref _callCount);

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _callCount);

        return Task.FromResult(_responder(request));
    }
}
