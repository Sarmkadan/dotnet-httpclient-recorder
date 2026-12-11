using System.Net;
using System.Text;

namespace HttpClientRecorder;

/// <summary>
/// Builds serializable snapshots of live <see cref="HttpRequestMessage"/> instances.
/// </summary>
public static class HttpMessageSnapshot
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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

        IEnumerable<KeyValuePair<string, IEnumerable<string>>> requestHeaders = request.Headers;

        string? body = null;
        if (request.Content is { } content)
        {
            // Buffering keeps the content re-readable, so the downstream send still gets the full body.
            await content.LoadIntoBufferAsync().ConfigureAwait(false);
            requestHeaders = request.Headers.Concat(content.Headers);
            body = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        var headers = HeaderRedactor.Redact(requestHeaders, options.RedactedRequestHeaders, options.RedactionStyle);

        return new RecordedRequest(request.Method.Method, uri.AbsoluteUri, headers, body);
    }

    /// <summary>
    /// Captures the status code, filtered headers and body of <paramref name="response"/>.
    /// </summary>
    /// <remarks>
    /// The response content is buffered in place so that the caller can still read it after the snapshot is taken.
    /// The body is stored as text only when its media type is textual and its bytes are valid UTF-8;
    /// otherwise it is stored as Base64 with <see cref="RecordedResponse.BodyEncoding"/> set to <c>"base64"</c>.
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

        IEnumerable<KeyValuePair<string, IEnumerable<string>>> responseHeaders = response.Headers;

        string? body = null;
        string? bodyEncoding = null;
        if (response.Content is { } content)
        {
            // Buffering keeps the content re-readable, so the caller can still consume the full body.
            await content.LoadIntoBufferAsync().ConfigureAwait(false);
            responseHeaders = response.Headers.Concat(content.Headers);
            var bytes = await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

            if (IsTextMediaType(content.Headers.ContentType?.MediaType) && TryDecodeStrictUtf8(bytes, out var text))
            {
                body = text;
            }
            else
            {
                body = Convert.ToBase64String(bytes);
                bodyEncoding = "base64";
            }
        }

        var headers = HeaderRedactor.Redact(responseHeaders, options.RedactedResponseHeaders, options.RedactionStyle);

        return new RecordedResponse((int)response.StatusCode, headers, body)
        {
            BodyEncoding = bodyEncoding,
        };
    }

    /// <summary>
    /// Rebuilds an <see cref="HttpResponseMessage"/> from <paramref name="recorded"/> so it can be returned to the caller in replay mode.
    /// </summary>
    /// <remarks>
    /// A body whose <see cref="RecordedResponse.BodyEncoding"/> is <c>"base64"</c> is replayed as the exact bytes it encodes;
    /// any other body is replayed as its UTF-8 bytes. The recorded <c>Content-Length</c> header is skipped because the content computes it.
    /// Each recorded header goes to the response headers when they accept it, otherwise to the content headers.
    /// </remarks>
    /// <param name="recorded">The recorded response to replay.</param>
    /// <param name="request">The request that produced the response; assigned to <see cref="HttpResponseMessage.RequestMessage"/>.</param>
    /// <returns>A new response message carrying the recorded status, headers and body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recorded"/> or <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException">The body is marked as Base64 but is not valid Base64.</exception>
    public static HttpResponseMessage ToResponseMessage(RecordedResponse recorded, HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(request);

        var bodyText = recorded.Body ?? string.Empty;
        var bodyBytes = string.Equals(recorded.BodyEncoding, "base64", StringComparison.OrdinalIgnoreCase)
            ? Convert.FromBase64String(bodyText)
            : Encoding.UTF8.GetBytes(bodyText);

        var response = new HttpResponseMessage((HttpStatusCode)recorded.StatusCode)
        {
            RequestMessage = request,
            Content = new ByteArrayContent(bodyBytes),
        };

        foreach (var (name, values) in recorded.Headers)
        {
            if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!response.Headers.TryAddWithoutValidation(name, values))
            {
                response.Content.Headers.TryAddWithoutValidation(name, values);
            }
        }

        return response;
    }

    private static bool TryDecodeStrictUtf8(byte[] bytes, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool IsTextMediaType(string? mediaType)
    {
        if (mediaType is null)
        {
            return false;
        }

        var type = mediaType.ToLowerInvariant();
        if (type.StartsWith("text/", StringComparison.Ordinal)
            || type is "application/x-www-form-urlencoded" or "application/javascript")
        {
            return true;
        }

        var slash = type.IndexOf('/');
        if (slash < 0)
        {
            return false;
        }

        var subtype = type[(slash + 1)..];
        return subtype is "json" or "xml" || subtype.EndsWith("+json", StringComparison.Ordinal) || subtype.EndsWith("+xml", StringComparison.Ordinal);
    }
}
