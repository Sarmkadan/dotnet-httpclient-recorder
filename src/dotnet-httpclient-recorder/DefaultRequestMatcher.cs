namespace HttpClientRecorder;

/// <summary>
/// Default <see cref="IRequestMatcher"/>. Compares HTTP method and URI, and optionally the body and
/// a set of headers, as configured by <see cref="RecorderOptions"/>.
/// </summary>
public sealed class DefaultRequestMatcher : IRequestMatcher
{
    private readonly bool _matchOnBody;
    private readonly string[] _matchOnHeaders;

    /// <summary>
    /// Creates a matcher from the given options. The matching settings are copied, so later changes to
    /// <paramref name="options"/> do not affect this instance.
    /// </summary>
    /// <param name="options">Recorder options that define which parts of a request take part in matching.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    public DefaultRequestMatcher(RecorderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _matchOnBody = options.MatchOnBody;
        _matchOnHeaders = options.MatchOnHeaders.ToArray();
    }

    /// <inheritdoc />
    public bool Matches(RecordedRequest live, RecordedRequest recorded)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(recorded);

        if (!string.Equals(live.Method, recorded.Method, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(live.Uri, recorded.Uri, StringComparison.Ordinal))
        {
            return false;
        }

        if (_matchOnBody && !string.Equals(live.Body ?? string.Empty, recorded.Body ?? string.Empty, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var name in _matchOnHeaders)
        {
            if (!HeaderValuesEqual(live.Headers, recorded.Headers, name))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HeaderValuesEqual(
        IReadOnlyDictionary<string, string[]> live,
        IReadOnlyDictionary<string, string[]> recorded,
        string name)
    {
        var liveValues = FindHeader(live, name);
        var recordedValues = FindHeader(recorded, name);

        if (liveValues is null || recordedValues is null)
        {
            return liveValues is null && recordedValues is null;
        }

        return liveValues.SequenceEqual(recordedValues, StringComparer.Ordinal);
    }

    private static string[]? FindHeader(IReadOnlyDictionary<string, string[]> headers, string name)
    {
        foreach (var header in headers)
        {
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return header.Value;
            }
        }

        return null;
    }
}
