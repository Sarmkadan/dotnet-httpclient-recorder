using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class CassetteTests
{
    private const string Uri = "https://api.example.com/items";

    private static readonly DateTimeOffset RecordedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static RecordedRequest Request(string method = "GET", string uri = Uri) =>
        new(method, uri, new Dictionary<string, string[]>(), null);

    private static RecordedResponse Response(string? body = null) =>
        new(200, new Dictionary<string, string[]>(), body);

    private static RecordedInteraction Interaction(string body, string method = "GET", string uri = Uri) =>
        new(Request(method, uri), Response(body), RecordedAt);

    private static IRequestMatcher Matcher { get; } = new StubMatcher();

    [Fact]
    public void Constructor_WhitespaceName_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>("name", () => new Cassette("   "));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Add_Null_ThrowsArgumentNullException()
    {
        var cassette = new Cassette("test");

        var ex = Assert.Throws<ArgumentNullException>("interaction", () => cassette.Add(null!));

        Assert.Equal("interaction", ex.ParamName);
    }

    [Fact]
    public void Find_NullMatcher_ThrowsArgumentNullException()
    {
        var cassette = new Cassette("test");

        var ex = Assert.Throws<ArgumentNullException>("matcher", () => cassette.Find(Request(), null!));

        Assert.Equal("matcher", ex.ParamName);
    }

    [Fact]
    public void Find_NullRequest_ThrowsArgumentNullException()
    {
        var cassette = new Cassette("test");

        var ex = Assert.Throws<ArgumentNullException>("request", () => cassette.Find(null!, Matcher));

        Assert.Equal("request", ex.ParamName);
    }

    [Fact]
    public void Add_AppendsInOrder()
    {
        var cassette = new Cassette("test");
        var first = Interaction("first");
        var second = Interaction("second", uri: Uri + "/2");

        cassette.Add(first);
        cassette.Add(second);

        Assert.Equal(2, cassette.Interactions.Count);
        Assert.Same(first, cassette.Interactions[0]);
        Assert.Same(second, cassette.Interactions[1]);
    }

    [Fact]
    public void Find_NoInteractions_ReturnsNull()
    {
        var cassette = new Cassette("test");

        Assert.Null(cassette.Find(Request(), Matcher));
    }

    [Fact]
    public void Find_MatchingInteraction_ReturnsFirstMatch()
    {
        var first = Interaction("first");
        var second = Interaction("second");
        var cassette = new Cassette("test", [first, second]);

        var found = cassette.Find(Request(), Matcher);

        Assert.Same(first, found);
    }

    [Fact]
    public void Find_ConsumeEnabled_SecondCallReturnsNextInteraction()
    {
        var first = Interaction("first");
        var second = Interaction("second");
        var cassette = new Cassette("test", [first, second], consumeInteractions: true);

        var firstFound = cassette.Find(Request(), Matcher);
        var secondFound = cassette.Find(Request(), Matcher);

        Assert.Same(first, firstFound);
        Assert.Same(second, secondFound);
    }

    [Fact]
    public void Find_ConsumeEnabled_AllConsumed_ReturnsNull()
    {
        var cassette = new Cassette("test", [Interaction("only")], consumeInteractions: true);

        Assert.NotNull(cassette.Find(Request(), Matcher));

        Assert.Null(cassette.Find(Request(), Matcher));
    }

    [Fact]
    public void Find_ConsumeDisabled_SameInteractionReturnedRepeatedly()
    {
        var only = Interaction("only");
        var cassette = new Cassette("test", [only], consumeInteractions: false);

        Assert.Same(only, cassette.Find(Request(), Matcher));
        Assert.Same(only, cassette.Find(Request(), Matcher));
    }

    private sealed class StubMatcher : IRequestMatcher
    {
        public bool Matches(RecordedRequest live, RecordedRequest recorded) =>
            string.Equals(live.Method, recorded.Method, StringComparison.OrdinalIgnoreCase)
            && string.Equals(live.Uri, recorded.Uri, StringComparison.Ordinal);
    }
}
