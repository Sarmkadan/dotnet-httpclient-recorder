using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class DefaultRequestMatcherTests
{
    private const string Uri = "https://api.example.com/items?id=1";

    private static RecordedRequest Request(
        string method = "GET",
        string uri = Uri,
        string? body = null,
        params (string Name, string[] Values)[] headers)
    {
        var dict = new Dictionary<string, string[]>();
        foreach (var (name, values) in headers)
        {
            dict[name] = values;
        }

        return new RecordedRequest(method, uri, dict, body);
    }

    private static DefaultRequestMatcher Matcher(Action<RecorderOptions>? configure = null)
    {
        var options = new RecorderOptions();
        configure?.Invoke(options);
        return new DefaultRequestMatcher(options);
    }

    [Fact]
    public void Constructor_RejectsNullOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new DefaultRequestMatcher(null!));
    }

    [Fact]
    public void Matches_SameMethodIgnoringCase_ReturnsTrue()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(Request(method: "get"), Request(method: "GET")));
    }

    [Fact]
    public void Matches_DifferentMethod_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Request(method: "POST"), Request(method: "GET")));
    }

    [Fact]
    public void Matches_DifferentUriCase_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Request(uri: Uri.ToUpperInvariant()), Request()));
    }

    [Fact]
    public void Matches_BodiesDifferIgnoredWhenMatchOnBodyDisabled_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnBody = false);

        Assert.True(matcher.Matches(Request(body: "a"), Request(body: "b")));
    }

    [Fact]
    public void Matches_BodiesDiffer_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Request(body: "a"), Request(body: "b")));
    }

    [Fact]
    public void Matches_NullAndEmptyBody_ReturnsTrue()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(Request(body: null), Request(body: "")));
    }

    [Fact]
    public void Matches_HeadersIgnoredWhenMatchOnHeadersEmpty_ReturnsTrue()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(
            Request(headers: ("X-Trace", ["1"])),
            Request(headers: ("X-Trace", ["2"]))));
    }

    [Fact]
    public void Matches_MatchedHeaderSameValuesDifferentNameCase_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Api-Version"));

        Assert.True(matcher.Matches(
            Request(headers: ("x-api-version", ["2", "3"])),
            Request(headers: ("X-API-VERSION", ["2", "3"]))));
    }

    [Fact]
    public void Matches_MatchedHeaderValuesOrderDiffers_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.False(matcher.Matches(
            Request(headers: ("Accept", ["a", "b"])),
            Request(headers: ("Accept", ["b", "a"]))));
    }

    [Fact]
    public void Matches_MatchedHeaderMissingOnBothSides_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Missing"));

        Assert.True(matcher.Matches(Request(), Request()));
    }

    [Fact]
    public void Matches_MatchedHeaderMissingOnOneSide_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Trace"));

        Assert.False(matcher.Matches(Request(headers: ("X-Trace", ["1"])), Request()));
        Assert.False(matcher.Matches(Request(), Request(headers: ("X-Trace", ["1"]))));
    }

    [Fact]
    public void Matches_UnlistedHeaderDiffers_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.True(matcher.Matches(
            Request(headers: [("Accept", ["json"]), ("X-Trace", ["1"])]),
            Request(headers: [("Accept", ["json"]), ("X-Trace", ["2"])])));
    }
}
