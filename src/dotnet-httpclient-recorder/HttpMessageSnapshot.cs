using System.Net.Http.Headers;

namespace HttpClientRecorder;

/// <summary>
/// Builds serializable snapshots of live <see cref="HttpRequestMessage"/> instances.
/// </summary>
public static class HttpMessageSnapshot
{
    /// <summary>
    /// Captures the method, URI, filtered headers and text body of <paramref name="request"/>.
    /// </summary>
    /// <remarks>
    /// The request body is buffered in place so that it can still be sent after the snapshot is taken.
    /// </remarks>
    /// <param name="request">The request to capture.</param>
    /// <param name="options">Recorder options; headers listed in <see cref="RecorderOptions.RedactedRequestHeaders"/> are dropped.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An immutable snapshot of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> or <paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException"><see cref="HttpRequestMessage.RequestUri"/> is <c>null</c> or relative.</exception>
    public static async Task<RecordedRequest> FromRequestAsync(
        HttpRequestMessage request,
        RecorderOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);

        if (request.RequestUri is not { IsAbsoluteUri: true } uri)
        {
            throw new InvalidOperationException("The request URI must be absolute to be recorded.");
        }

        var headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        CopyHeaders(request.Headers, options, headers);

        string? body = null;
        if (request.Content is { } content)
        {
            // Buffering keeps the content re-readable, so the downstream send still gets the full body.
            await content.LoadIntoBufferAsync().ConfigureAwait(false);
            CopyHeaders(content.Headers, options, headers);
            body = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        return new RecordedRequest(request.Method.Method, uri.AbsoluteUri, headers, body);
    }

    /// <summary>
    /// Captures the status code, filtered headers and text body of <paramref name="response"/>.
    /// </summary>
    /// <remarks>
    /// The response content is buffered in place so that the caller can still read it after the snapshot is taken.
    /// </remarks>
    /// <param name="response">The response to capture.</param>
    /// <param name="options">Recorder options; headers listed in <see cref="RecorderOptions.RedactedResponseHeaders"/> are dropped.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An immutable snapshot of the response.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="response"/> or <paramref name="options"/> is <c>null</c>.</exception>
    public static async Task<RecordedResponse> FromResponseAsync(
        HttpResponseMessage response,
        RecorderOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(options);

        var headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        void CopyResponseHeaders(HttpHeaders source)
        {
            foreach (var (name, values) in source)
            {
                if (options.RedactedResponseHeaders.Contains(name))
                {
                    continue;
                }

                headers[name] = headers.TryGetValue(name, out var existing)
                    ? [.. existing, .. values]
                    : [.. values];
            }
        }

        CopyResponseHeaders(response.Headers);

        string? body = null;
        if (response.Content is { } content)
        {
            // Buffering keeps the content re-readable, so the caller can still consume the full body.
            await content.LoadIntoBufferAsync().ConfigureAwait(false);
            CopyResponseHeaders(content.Headers);
            body = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        return new RecordedResponse((int)response.StatusCode, headers, body);
    }

    private static void CopyHeaders(
        HttpHeaders source,
        RecorderOptions options,
        Dictionary<string, string[]> target)
    {
        foreach (var (name, values) in source)
        {
            if (options.RedactedRequestHeaders.Contains(name))
            {
                continue;
            }

            target[name] = target.TryGetValue(name, out var existing)
                ? [.. existing, .. values]
                : [.. values];
        }
    }
}
