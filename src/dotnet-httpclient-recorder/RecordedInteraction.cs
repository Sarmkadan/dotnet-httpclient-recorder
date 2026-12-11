using System.Text.Json.Serialization;

namespace HttpClientRecorder;

/// <summary>
/// A serializable snapshot of an HTTP request.
/// </summary>
/// <param name="Method">HTTP method (GET, POST, ...).</param>
/// <param name="Uri">Absolute request URI.</param>
/// <param name="Headers">Request headers after filtering.</param>
/// <param name="Body">Request body as text, or <c>null</c> if none.</param>
public sealed record RecordedRequest(
    string Method,
    string Uri,
    IReadOnlyDictionary<string, string[]> Headers,
    string? Body);

/// <summary>
/// A serializable snapshot of an HTTP response.
/// </summary>
/// <param name="StatusCode">Numeric HTTP status code.</param>
/// <param name="Headers">Response headers after filtering.</param>
/// <param name="Body">Response body as text, or <c>null</c> if none. Holds Base64 text when <see cref="BodyEncoding"/> is <c>"base64"</c>.</param>
public sealed record RecordedResponse(
    int StatusCode,
    IReadOnlyDictionary<string, string[]> Headers,
    string? Body)
{
    /// <summary>
    /// Encoding of <see cref="Body"/>: <c>"base64"</c> for raw bytes, or <c>null</c> (also <c>"utf8"</c> when read) for text.
    /// Omitted from the JSON file when <c>null</c>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BodyEncoding { get; init; }
}

/// <summary>
/// A single request/response pair stored in a cassette.
/// </summary>
/// <param name="Request">The recorded request.</param>
/// <param name="Response">The recorded response.</param>
/// <param name="RecordedAt">UTC timestamp when the interaction was captured.</param>
public sealed record RecordedInteraction(
    RecordedRequest Request,
    RecordedResponse Response,
    DateTimeOffset RecordedAt);
