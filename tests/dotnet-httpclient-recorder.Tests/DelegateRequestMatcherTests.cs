using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class DelegateRequestMatcherTests
{
    private static RecordedRequest Request(string uri)
    {
        return new RecordedRequest("GET", uri, new Dictionary<string, string[]>(), null);
    }

    [Fact]
    public void Constructor_NullPredicate_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new DelegateRequestMatcher(null!));
    }

    [Fact]
    public void Matches_PredicateReturnsTrue_ReturnsTrue()
    {
        var matcher = new DelegateRequestMatcher((live, rec) => live.Uri.StartsWith("https://api", StringComparison.Ordinal));

        Assert.True(matcher.Matches(Request("https://api.example.com/x"), Request("https://other")));
    }

    [Fact]
    public void Matches_PredicateReturnsFalse_ReturnsFalse()
    {
        var matcher = new DelegateRequestMatcher((live, rec) => live.Uri.StartsWith("https://api", StringComparison.Ordinal));

        Assert.False(matcher.Matches(Request("https://other/x"), Request("https://api.example.com/x")));
    }

    [Fact]
    public void Matches_PredicateReceivesLiveFirstAndRecordedSecond()
    {
        var matcher = new DelegateRequestMatcher((live, rec) => live.Uri == "live" && rec.Uri == "recorded");

        Assert.True(matcher.Matches(Request("live"), Request("recorded")));
        Assert.False(matcher.Matches(Request("recorded"), Request("live")));
    }
}
