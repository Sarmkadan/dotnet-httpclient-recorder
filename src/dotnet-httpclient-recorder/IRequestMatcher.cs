using System.Text;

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
    private const int MaxCandidates = 5;

    /// <summary>
    /// Creates a new instance without cassette context.
    /// </summary>
    /// <param name="request">The request that had no match.</param>
    public CassetteMissException(RecordedRequest request)
        : base(Describe(request))
    {
        Request = request;
        Candidates = Array.Empty<RecordedInteraction>();
    }

    /// <summary>
    /// Creates a new instance with the cassette context needed to diagnose a near miss.
    /// </summary>
    /// <param name="request">The request that had no match.</param>
    /// <param name="cassetteName">Name of the cassette that was searched.</param>
    /// <param name="candidates">Interactions held by the cassette. Those sharing the request's path are listed in the message.</param>
    public CassetteMissException(
        RecordedRequest request,
        string cassetteName,
        IReadOnlyList<RecordedInteraction> candidates)
        : base(BuildMessage(request, cassetteName, candidates))
    {
        Request = request;
        CassetteName = cassetteName;
        Candidates = candidates;
    }

    /// <summary>
    /// The request that could not be matched.
    /// </summary>
    public RecordedRequest Request { get; }

    /// <summary>
    /// Name of the cassette that was searched, or <c>null</c> when the exception was raised without cassette context.
    /// </summary>
    public string? CassetteName { get; }

    /// <summary>
    /// Interactions held by the cassette at the time of the miss. Empty when no cassette context was provided.
    /// </summary>
    public IReadOnlyList<RecordedInteraction> Candidates { get; }

    private static string Describe(RecordedRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return $"No recorded interaction matches {request.Method} {request.Uri}.";
    }

    private static string BuildMessage(
        RecordedRequest request,
        string cassetteName,
        IReadOnlyList<RecordedInteraction> candidates)
    {
        ArgumentNullException.ThrowIfNull(request);

        var builder = new StringBuilder();
        builder.Append("No recorded interaction matches ").Append(request.Method).Append(' ').Append(request.Uri).Append('.');
        builder.AppendLine().Append("Cassette: ").Append(cassetteName);
        builder.AppendLine().Append("Live request: ").Append(request.Method).Append(' ').Append(request.Uri);

        if (request.Body is not null)
        {
            builder.AppendLine().Append("Body length: ").Append(request.Body.Length);
        }

        var livePath = TryGetAbsolutePath(request.Uri);
        if (livePath is null)
        {
            return builder.ToString();
        }

        var nearMisses = candidates
            .Where(candidate => string.Equals(TryGetAbsolutePath(candidate.Request.Uri), livePath, StringComparison.Ordinal))
            .Take(MaxCandidates)
            .ToList();

        if (nearMisses.Count == 0)
        {
            return builder.ToString();
        }

        builder.AppendLine().Append("Recorded interactions with the same path:");
        foreach (var candidate in nearMisses)
        {
            builder.AppendLine().Append("  ").Append(candidate.Request.Method).Append(' ').Append(candidate.Request.Uri);
        }

        return builder.ToString();
    }

    private static string? TryGetAbsolutePath(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ? parsed.AbsolutePath : null;
}
