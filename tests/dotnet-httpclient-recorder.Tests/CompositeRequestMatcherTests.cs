using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class CompositeRequestMatcherTests
{
    private static RecordedRequest Request(string method = "GET", string uri = "https://api.example.com/items")
    {
        return new RecordedRequest(method, uri, new Dictionary<string, string[]>(), null);
    }

    private static DelegateRequestMatcher Always(bool result)
    {
        return new DelegateRequestMatcher((_, _) => result);
    }

    [Fact]
    public void Constructor_EmptyParams_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new CompositeRequestMatcher());
    }

    [Fact]
    public void Constructor_NullEntry_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new CompositeRequestMatcher(Always(true), null!));
    }

    [Fact]
    public void Constructor_EmptyEnumerable_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new CompositeRequestMatcher(Array.Empty<IRequestMatcher>().AsEnumerable()));
    }

    [Fact]
    public void Constructor_NullEnumerable_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new CompositeRequestMatcher((IEnumerable<IRequestMatcher>)null!));
    }

    [Fact]
    public void Matchers_ReturnsInnerMatchersInOrder()
    {
        var first = Always(true);
        var second = Always(true);

        var composite = new CompositeRequestMatcher(first, second);

        Assert.Equal(new IRequestMatcher[] { first, second }, composite.Matchers);
    }

    [Fact]
    public void Matches_AllInnerMatchersTrue_ReturnsTrue()
    {
        var composite = new CompositeRequestMatcher(Always(true), Always(true));

        Assert.True(composite.Matches(Request(), Request()));
    }

    [Fact]
    public void Matches_AnyInnerMatcherFalse_ReturnsFalse()
    {
        var composite = new CompositeRequestMatcher(Always(true), Always(false), Always(true));

        Assert.False(composite.Matches(Request(), Request()));
    }

    [Fact]
    public void Matches_FirstMatcherFalse_DoesNotEvaluateRemainingMatchers()
    {
        var calls = 0;
        var composite = new CompositeRequestMatcher(
            Always(false),
            new DelegateRequestMatcher((_, _) => { calls++; return true; }));

        Assert.False(composite.Matches(Request(), Request()));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Matches_PassesLiveAndRecordedToInnerMatchers()
    {
        RecordedRequest? seenLive = null;
        RecordedRequest? seenRecorded = null;
        var live = Request(uri: "https://live");
        var recorded = Request(uri: "https://recorded");
        var composite = new CompositeRequestMatcher(new DelegateRequestMatcher((l, r) =>
        {
            seenLive = l;
            seenRecorded = r;
            return true;
        }));

        composite.Matches(live, recorded);

        Assert.Same(live, seenLive);
        Assert.Same(recorded, seenRecorded);
    }
}
