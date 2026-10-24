using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class DefaultRequestMatcherTests
{
    private const string Url = "https://api.example.com/items?id=1";

    private static RecordedRequest Req(
        string method,
        string uri,
        string? body = null,
        params (string Name, string Value)[] headers)
    {
        var grouped = headers
            .GroupBy(header => header.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(header => header.Value).ToArray(), StringComparer.Ordinal);

        return new RecordedRequest(method, uri, grouped, body);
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
    public void Matches_NullLive_ThrowsArgumentNullException()
    {
        var matcher = Matcher();

        var ex = Assert.Throws<ArgumentNullException>("live", () => matcher.Matches(null!, Req("GET", Url)));

        Assert.Equal("live", ex.ParamName);
    }

    [Fact]
    public void Matches_NullRecorded_ThrowsArgumentNullException()
    {
        var matcher = Matcher();

        var ex = Assert.Throws<ArgumentNullException>("recorded", () => matcher.Matches(Req("GET", Url), null!));

        Assert.Equal("recorded", ex.ParamName);
    }

    [Fact]
    public void Matches_SameMethodAndUri_ReturnsTrue()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(Req("GET", Url), Req("GET", Url)));
    }

    [Fact]
    public void Matches_MethodDiffersInCase_ReturnsTrue()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(Req("get", Url), Req("GET", Url)));
    }

    [Fact]
    public void Matches_DifferentMethod_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Req("POST", Url), Req("GET", Url)));
    }

    [Fact]
    public void Matches_DifferentUri_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Req("GET", Url), Req("GET", "https://api.example.com/other?id=1")));
    }

    [Fact]
    public void Matches_DifferentQueryString_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Req("GET", Url), Req("GET", "https://api.example.com/items?id=2")));
    }

    [Fact]
    public void Matches_UriDiffersInCase_ReturnsFalse()
    {
        var matcher = Matcher();

        Assert.False(matcher.Matches(Req("GET", Url.ToUpperInvariant()), Req("GET", Url)));
    }

    [Fact]
    public void Matches_BodyDiffers_MatchOnBodyTrue_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnBody = true);

        Assert.False(matcher.Matches(Req("POST", Url, body: "a"), Req("POST", Url, body: "b")));
    }

    [Fact]
    public void Matches_BodyDiffers_MatchOnBodyFalse_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnBody = false);

        Assert.True(matcher.Matches(Req("POST", Url, body: "a"), Req("POST", Url, body: "b")));
    }

    [Fact]
    public void Matches_NullAndEmptyBody_TreatedEqual()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(Req("POST", Url, body: null), Req("POST", Url, body: "")));
    }

    [Fact]
    public void Matches_MatchOnHeaders_HeaderValueDiffers_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.False(matcher.Matches(
            Req("GET", Url, headers: ("Accept", "application/xml")),
            Req("GET", Url, headers: ("Accept", "application/json"))));
    }

    [Fact]
    public void Matches_MatchOnHeaders_HeaderNameCaseDiffers_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.True(matcher.Matches(
            Req("GET", Url, headers: ("Accept", "application/json")),
            Req("GET", Url, headers: ("accept", "application/json"))));
    }

    [Fact]
    public void Matches_MatchOnHeaders_MultiValueNameCaseDiffers_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Api-Version"));

        Assert.True(matcher.Matches(
            Req("GET", Url, headers: [("x-api-version", "2"), ("x-api-version", "3")]),
            Req("GET", Url, headers: [("X-API-VERSION", "2"), ("X-API-VERSION", "3")])));
    }

    [Fact]
    public void Matches_MatchOnHeaders_HeaderValuesOrderDiffers_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.False(matcher.Matches(
            Req("GET", Url, headers: [("Accept", "a"), ("Accept", "b")]),
            Req("GET", Url, headers: [("Accept", "b"), ("Accept", "a")])));
    }

    [Fact]
    public void Matches_MatchOnHeaders_HeaderMissingOnBothSides_ReturnsTrue()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Missing"));

        Assert.True(matcher.Matches(Req("GET", Url), Req("GET", Url)));
    }

    [Fact]
    public void Matches_MatchOnHeaders_HeaderMissingOnOneSide_ReturnsFalse()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("X-Trace"));

        Assert.False(matcher.Matches(Req("GET", Url, headers: ("X-Trace", "1")), Req("GET", Url)));
        Assert.False(matcher.Matches(Req("GET", Url), Req("GET", Url, headers: ("X-Trace", "1"))));
    }

    [Fact]
    public void Matches_HeaderNotInMatchOnHeaders_Ignored()
    {
        var matcher = Matcher(o => o.MatchOnHeaders.Add("Accept"));

        Assert.True(matcher.Matches(
            Req("GET", Url, headers: [("Accept", "json"), ("X-Trace", "1")]),
            Req("GET", Url, headers: [("Accept", "json"), ("X-Trace", "2")])));
    }

    [Fact]
    public void Matches_NoMatchOnHeaders_HeadersIgnored()
    {
        var matcher = Matcher();

        Assert.True(matcher.Matches(
            Req("GET", Url, headers: ("X-Trace", "1")),
            Req("GET", Url, headers: ("X-Trace", "2"))));
    }
}
