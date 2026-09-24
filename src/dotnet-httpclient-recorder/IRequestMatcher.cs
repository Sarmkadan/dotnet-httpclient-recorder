namespace HttpClientRecorder;

/// <summary>
/// Decides whether a live request corresponds to a previously recorded one.
/// </summary>
public interface IRequestMatcher
{
    /// <summary>
    /// Returns <c>true</c> if <paramref name="recorded"/> should be replayed for <paramref name="live"/>.
    /// </summary>
    /// <param name="live">The request being made now.</param>
    /// <param name="recorded">A request stored in the cassette.</param>
    bool Matches(RecordedRequest live, RecordedRequest recorded);
}

/// <summary>
/// Thrown in <see cref="RecordMode.Replay"/> when no recorded interaction matches the live request.
/// </summary>
public sealed class CassetteMissException : Exception
{
    /// <summary>
    /// Creates a new instance.
    /// </summary>
    /// <param name="request">The request that had no match.</param>
    public CassetteMissException(RecordedRequest request)
        : base($"No recorded interaction matches {request.Method} {request.Uri}.")
    {
        Request = request;
    }

    /// <summary>
    /// The request that could not be matched.
    /// </summary>
    public RecordedRequest Request { get; }
}
