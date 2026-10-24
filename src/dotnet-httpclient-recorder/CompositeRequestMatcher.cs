namespace HttpClientRecorder;

/// <summary>
/// <see cref="IRequestMatcher"/> that combines several matchers. A live request matches a recorded one only
/// when every inner matcher returns <c>true</c>. Inner matchers are evaluated in order and evaluation stops
/// at the first one that rejects the pair.
/// </summary>
public sealed class CompositeRequestMatcher : IRequestMatcher
{
    private readonly IRequestMatcher[] _matchers;

    /// <summary>
    /// Creates a composite from the given matchers.
    /// </summary>
    /// <param name="matchers">The matchers to combine. Must contain at least one matcher, and no <c>null</c> entries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="matchers"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="matchers"/> is empty or contains <c>null</c>.</exception>
    public CompositeRequestMatcher(params IRequestMatcher[] matchers)
        : this((IEnumerable<IRequestMatcher>)matchers)
    {
    }

    /// <summary>
    /// Creates a composite from the given matchers.
    /// </summary>
    /// <param name="matchers">The matchers to combine. Must contain at least one matcher, and no <c>null</c> entries.
    /// The sequence is enumerated once; later changes to the source do not affect this instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="matchers"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="matchers"/> is empty or contains <c>null</c>.</exception>
    public CompositeRequestMatcher(IEnumerable<IRequestMatcher> matchers)
    {
        ArgumentNullException.ThrowIfNull(matchers);

        _matchers = matchers.ToArray();

        if (_matchers.Length == 0)
        {
            throw new ArgumentException("At least one matcher is required.", nameof(matchers));
        }

        if (Array.IndexOf(_matchers, null) >= 0)
        {
            throw new ArgumentException("Matchers must not contain null entries.", nameof(matchers));
        }

        Matchers = Array.AsReadOnly(_matchers);
    }

    /// <summary>
    /// The inner matchers, in evaluation order.
    /// </summary>
    public IReadOnlyList<IRequestMatcher> Matchers { get; }

    /// <inheritdoc />
    public bool Matches(RecordedRequest live, RecordedRequest recorded)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(recorded);

        foreach (var matcher in _matchers)
        {
            if (!matcher.Matches(live, recorded))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// <see cref="IRequestMatcher"/> that delegates the decision to a user-supplied function, for ad-hoc matching
/// rules without a dedicated class.
/// </summary>
/// <example>
/// <code>
/// var matcher = new DelegateRequestMatcher((live, rec) => live.Uri.StartsWith("/api/", StringComparison.Ordinal));
/// </code>
/// </example>
public sealed class DelegateRequestMatcher : IRequestMatcher
{
    private readonly Func<RecordedRequest, RecordedRequest, bool> _predicate;

    /// <summary>
    /// Creates a matcher that returns the result of <paramref name="predicate"/>.
    /// </summary>
    /// <param name="predicate">
    /// Function receiving the live request first and the recorded request second. Returns <c>true</c> when they match.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <c>null</c>.</exception>
    public DelegateRequestMatcher(Func<RecordedRequest, RecordedRequest, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        _predicate = predicate;
    }

    /// <inheritdoc />
    public bool Matches(RecordedRequest live, RecordedRequest recorded)
    {
        return _predicate(live, recorded);
    }
}
