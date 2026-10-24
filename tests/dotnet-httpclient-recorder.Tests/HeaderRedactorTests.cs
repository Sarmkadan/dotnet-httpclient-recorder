using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class HeaderRedactorTests
{
    private static ISet<string> Names(params string[] names) =>
        new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

    private static KeyValuePair<string, IEnumerable<string>> Header(string name, params string[] values) =>
        new(name, values);

    [Fact]
    public void Redact_RemoveStyle_DropsMatchingHeaders()
    {
        var headers = new[]
        {
            Header("Accept", "application/json"),
            Header("Authorization", "Bearer secret"),
        };

        var result = HeaderRedactor.Redact(headers, Names("Authorization"));

        Assert.Single(result);
        Assert.Equal(["application/json"], result["Accept"]);
        Assert.False(result.ContainsKey("Authorization"));
    }

    [Fact]
    public void Redact_MaskStyle_ReplacesValueWithRedactedMarker()
    {
        var headers = new[]
        {
            Header("Accept", "application/json"),
            Header("Authorization", "Bearer secret", "Bearer other"),
        };

        var result = HeaderRedactor.Redact(headers, Names("Authorization"), RedactionStyle.Mask);

        Assert.Equal(["application/json"], result["Accept"]);
        Assert.Equal(["[REDACTED]"], result["Authorization"]);
    }

    [Fact]
    public void Redact_NameComparison_IsCaseInsensitive()
    {
        var headers = new[] { Header("authorization", "Bearer secret") };

        var result = HeaderRedactor.Redact(headers, Names("Authorization"));

        Assert.Empty(result);
    }

    [Fact]
    public void Redact_DuplicateNames_ConcatenatesValuesInOrder()
    {
        var headers = new[]
        {
            Header("X-Trace", "request"),
            Header("x-trace", "content-a", "content-b"),
        };

        var result = HeaderRedactor.Redact(headers, Names());

        Assert.Single(result);
        Assert.Equal(["request", "content-a", "content-b"], result["X-Trace"]);
    }

    [Fact]
    public void Redact_ResultKeys_AreCaseInsensitive()
    {
        var result = HeaderRedactor.Redact([Header("Accept", "text/plain")], Names());

        Assert.Equal(["text/plain"], result["ACCEPT"]);
    }

    [Fact]
    public void Redact_NoRedactedNames_KeepsAllHeaders()
    {
        var headers = new[] { Header("Accept", "text/plain"), Header("Cookie", "a=b") };

        var result = HeaderRedactor.Redact(headers, Names());

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Redact_NullHeaders_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => HeaderRedactor.Redact(null!, Names()));
    }

    [Fact]
    public void Redact_NullRedactedNames_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => HeaderRedactor.Redact([], null!));
    }
}
