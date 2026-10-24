using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class CassetteMissExceptionTests
{
    private static RecordedResponse Response() => new(200, new Dictionary<string, string[]>(), null);

    private static RecordedInteraction Interaction(string method, string uri, string? body = null)
    {
        var request = new RecordedRequest(method, uri, new Dictionary<string, string[]>(), body);
        return new RecordedInteraction(request, Response(), DateTimeOffset.UnixEpoch);
    }

    [Fact]
    public void Constructor_RequestOnly_LeavesCassetteNameNullAndCandidatesEmpty()
    {
        var exception = new CassetteMissException(new RecordedRequest("GET", "https://api.example.com/a", new Dictionary<string, string[]>(), null));

        Assert.Null(exception.CassetteName);
        Assert.Empty(exception.Candidates);
        Assert.Equal("No recorded interaction matches GET https://api.example.com/a.", exception.Message);
    }

    [Fact]
    public void Constructor_WithCassette_ExposesCassetteNameAndCandidates()
    {
        var candidates = new[] { Interaction("GET", "https://api.example.com/a") };
        var request = new RecordedRequest("GET", "https://api.example.com/a?x=1", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request, "Cassette_One", candidates);

        Assert.Equal("Cassette_One", exception.CassetteName);
        Assert.Same(candidates, exception.Candidates);
        Assert.Same(request, exception.Request);
    }

    [Fact]
    public void Message_WithSamePathCandidates_ListsThemOnePerLine()
    {
        var candidates = new[]
        {
            Interaction("GET", "https://api.example.com/items?page=1"),
            Interaction("POST", "https://api.example.com/items"),
            Interaction("GET", "https://api.example.com/other"),
        };
        var request = new RecordedRequest("GET", "https://api.example.com/items?page=2", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request, "Cassette_One", candidates);

        Assert.Contains("Cassette: Cassette_One", exception.Message);
        Assert.Contains("Live request: GET https://api.example.com/items?page=2", exception.Message);
        Assert.Contains("  GET https://api.example.com/items?page=1", exception.Message);
        Assert.Contains("  POST https://api.example.com/items", exception.Message);
        Assert.DoesNotContain("https://api.example.com/other", exception.Message);
        Assert.DoesNotContain("Body length", exception.Message);
    }

    [Fact]
    public void Message_MoreThanFiveSamePathCandidates_ListsFive()
    {
        var candidates = Enumerable.Range(1, 8)
            .Select(i => Interaction("GET", $"https://api.example.com/items?page={i}"))
            .ToList();
        var request = new RecordedRequest("GET", "https://api.example.com/items?page=99", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request, "Cassette_One", candidates);

        Assert.Contains("?page=5", exception.Message);
        Assert.DoesNotContain("?page=6", exception.Message);
    }

    [Fact]
    public void Message_WithBody_IncludesBodyLength()
    {
        var request = new RecordedRequest("POST", "https://api.example.com/items", new Dictionary<string, string[]>(), "{\"a\":1}");

        var exception = new CassetteMissException(request, "Cassette_One", Array.Empty<RecordedInteraction>());

        Assert.Contains("Body length: 7", exception.Message);
    }

    [Fact]
    public void Message_NoSamePathCandidates_OmitsCandidateSection()
    {
        var candidates = new[] { Interaction("GET", "https://api.example.com/other") };
        var request = new RecordedRequest("GET", "https://api.example.com/items", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request, "Cassette_One", candidates);

        Assert.DoesNotContain("same path", exception.Message);
        Assert.DoesNotContain("https://api.example.com/other", exception.Message);
    }

    [Fact]
    public void Constructor_SetsRequestProperty()
    {
        var request = new RecordedRequest("GET", "https://api.example.com/a", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request);

        Assert.Same(request, exception.Request);
    }

    [Fact]
    public void Message_ContainsMethodAndUri()
    {
        var request = new RecordedRequest("POST", "https://api.example.com/orders", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request);

        Assert.Contains("POST", exception.Message);
        Assert.Contains("https://api.example.com/orders", exception.Message);
    }

    [Fact]
    public void Exception_IsSealedAndDerivesFromException()
    {
        Assert.True(typeof(CassetteMissException).IsSealed);
        Assert.True(typeof(CassetteMissException).IsSubclassOf(typeof(Exception)));
    }

    [Fact]
    public void Constructor_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new CassetteMissException(null!));
    }

    [Fact]
    public void Message_WithCandidates_ListsNearMisses()
    {
        var candidates = new[]
        {
            Interaction("GET", "https://api.example.com/orders?status=open"),
            Interaction("GET", "https://api.example.com/invoices?status=open"),
        };
        var request = new RecordedRequest("GET", "https://api.example.com/orders?status=closed", new Dictionary<string, string[]>(), null);

        var exception = new CassetteMissException(request, "Cassette_One", candidates);

        Assert.Contains("https://api.example.com/orders?status=open", exception.Message);
        Assert.DoesNotContain("https://api.example.com/invoices", exception.Message);
    }
}
