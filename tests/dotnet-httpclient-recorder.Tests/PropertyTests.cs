using FsCheck;
using FsCheck.Xunit;

namespace HttpClientRecorder.Tests;

public sealed class PropertyTests : IDisposable
{
    private const string CassetteName = "PropertyCassette";
    private const string Mask = "[REDACTED]";

    private readonly List<string> _directories = new();

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Property(MaxTest = 200, Arbitrary = new[] { typeof(PropertyGenerators) })]
    public bool SaveThenLoad_PreservesInteractions(CassetteCase cassette)
    {
        var directory = NewDirectory();
        var store = new FileCassetteStore(directory);

        store.SaveAsync(new Cassette(CassetteName, cassette.Interactions)).GetAwaiter().GetResult();
        var loaded = store.LoadAsync(CassetteName).GetAwaiter().GetResult();

        return SameInteractions(cassette.Interactions, loaded.Interactions);
    }

    [Property(MaxTest = 200, Arbitrary = new[] { typeof(PropertyGenerators) })]
    public bool Redact_NeverOutputsRedactedName(RedactionCase redaction)
    {
        var redacted = ToNameSet(redaction.Redacted);
        var result = HeaderRedactor.Redact(ToPairs(redaction.Headers), redacted, RedactionStyle.Remove);

        return result.Keys.All(key => !redacted.Contains(key));
    }

    [Property(MaxTest = 200, Arbitrary = new[] { typeof(PropertyGenerators) })]
    public bool Redact_MaskStyle_EveryRedactedPresentNameMapsToSingleMarker(RedactionCase redaction)
    {
        var redacted = ToNameSet(redaction.Redacted);
        var result = HeaderRedactor.Redact(ToPairs(redaction.Headers), redacted, RedactionStyle.Mask);

        var everyPresentRedactedNameIsMasked = redaction.Headers
            .Where(header => redacted.Contains(header.Name))
            .All(header => result.TryGetValue(header.Name, out var values) && values.SequenceEqual(new[] { Mask }));

        var everyRedactedOutputIsSingleMarker = result
            .Where(pair => redacted.Contains(pair.Key))
            .All(pair => pair.Value.SequenceEqual(new[] { Mask }));

        return everyPresentRedactedNameIsMasked && everyRedactedOutputIsSingleMarker;
    }

    [Property(MaxTest = 200, Arbitrary = new[] { typeof(PropertyGenerators) })]
    public bool Redact_PreservesTotalValueCountOfUnredacted(RedactionCase redaction)
    {
        var redacted = ToNameSet(redaction.Redacted);
        var result = HeaderRedactor.Redact(ToPairs(redaction.Headers), redacted, RedactionStyle.Remove);

        var expectedValueCount = redaction.Headers
            .Where(header => !redacted.Contains(header.Name))
            .Sum(header => header.Values.Length);
        var actualValueCount = result.Values.Sum(values => values.Length);

        return expectedValueCount == actualValueCount;
    }

    [Property(MaxTest = 200, Arbitrary = new[] { typeof(PropertyGenerators) })]
    public bool DefaultRequestMatcher_IsReflexive(RecordedRequest request)
    {
        var options = new RecorderOptions();
        foreach (var name in request.Headers.Keys)
        {
            options.MatchOnHeaders.Add(name);
        }

        return new DefaultRequestMatcher(options).Matches(request, request);
    }

    private string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "PropertyTests", Guid.NewGuid().ToString("N"));
        _directories.Add(directory);
        return directory;
    }

    private static HashSet<string> ToNameSet(IEnumerable<string> names)
    {
        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<KeyValuePair<string, IEnumerable<string>>> ToPairs(IEnumerable<HeaderEntry> headers)
    {
        return headers.Select(header => new KeyValuePair<string, IEnumerable<string>>(header.Name, header.Values));
    }

    private static bool SameInteractions(IReadOnlyList<RecordedInteraction> expected, IReadOnlyList<RecordedInteraction> actual)
    {
        if (expected.Count != actual.Count)
        {
            return false;
        }

        for (var i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var a = actual[i];

            var same = e.Request.Method == a.Request.Method
                && e.Request.Uri == a.Request.Uri
                && e.Request.Body == a.Request.Body
                && SameHeaders(e.Request.Headers, a.Request.Headers)
                && e.Response.StatusCode == a.Response.StatusCode
                && e.Response.Body == a.Response.Body
                && SameHeaders(e.Response.Headers, a.Response.Headers)
                && e.RecordedAt.UtcTicks == a.RecordedAt.UtcTicks;

            if (!same)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameHeaders(IReadOnlyDictionary<string, string[]> expected, IReadOnlyDictionary<string, string[]> actual)
    {
        if (expected.Count != actual.Count)
        {
            return false;
        }

        return expected.Zip(actual, (e, a) => e.Key == a.Key && e.Value.SequenceEqual(a.Value)).All(same => same);
    }
}

public sealed record HeaderEntry(string Name, string[] Values);

public sealed record RedactionCase(IReadOnlyList<HeaderEntry> Headers, IReadOnlyList<string> Redacted);

public sealed record CassetteCase(IReadOnlyList<RecordedInteraction> Interactions);

public static class PropertyGenerators
{
    private const string TokenChars = "!#$%&'*+-.^_`|~0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string HostChars = "abcdefghijklmnopqrstuvwxyz0123456789";

    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];
    private static readonly string[] HeaderNamePool =
        ["Authorization", "authorization", "COOKIE", "Set-Cookie", "set-cookie", "X-Api-Key", "accept", "Accept"];
    private static readonly char[] SpecialChars = ['"', '\\', ' ', '/', '\t', '\n', '\r', '{', '}', '[', ']', ':', ','];
    private static readonly string[] JsonFragments =
        ["\"", "\\", "\\\"", "\\\\", "{", "}", "[", "]", ":", ",", "null", "true", "1.5e10", "\\u0041", "\n", "\t"];

    public static Arbitrary<CassetteCase> CassetteCases() => Arb.From(Cassettes());

    public static Arbitrary<RedactionCase> RedactionCases() => Arb.From(Redactions());

    public static Arbitrary<RecordedRequest> RecordedRequests() => Arb.From(Requests());

    private static Gen<CassetteCase> Cassettes()
    {
        return Gen.ListOf(Interactions()).Select(list => new CassetteCase(list.ToList()));
    }

    private static Gen<RedactionCase> Redactions()
    {
        var names = Gen.OneOf(Gen.Elements(HeaderNamePool), Token());

        return GenExtensions.Zip(
            HeaderList(names),
            Gen.ListOf(names),
            (headers, redacted) => new RedactionCase(headers, redacted.ToList()));
    }

    private static Gen<RecordedRequest> Requests()
    {
        return GenExtensions.Zip(
            GenExtensions.Zip(Gen.OneOf(Gen.Elements(Methods), Token()), RequestUri(), (method, uri) => (method, uri)),
            GenExtensions.Zip(Headers(), Body(), (headers, body) => (headers, body)),
            (head, tail) => new RecordedRequest(head.method, head.uri, tail.headers, tail.body));
    }

    private static Gen<RecordedInteraction> Interactions()
    {
        return GenExtensions.Zip(
            Requests(),
            Responses(),
            Timestamps(),
            (request, response, recordedAt) => new RecordedInteraction(request, response, recordedAt));
    }

    private static Gen<RecordedResponse> Responses()
    {
        return GenExtensions.Zip(
            Gen.Choose(100, 599),
            Headers(),
            Body(),
            (statusCode, headers, body) => new RecordedResponse(statusCode, headers, body));
    }

    private static Gen<DateTimeOffset> Timestamps()
    {
        return GenExtensions.Zip(
            Gen.Choose(0, int.MaxValue),
            Gen.Choose(0, 9_999_999),
            Gen.Choose(-720, 840),
            (seconds, ticks, offsetMinutes) => new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero)
                .AddTicks(seconds * TimeSpan.TicksPerSecond + ticks)
                .ToOffset(TimeSpan.FromMinutes(offsetMinutes)));
    }

    private static Gen<IReadOnlyDictionary<string, string[]>> Headers()
    {
        return HeaderList(Token()).Select(entries => ToHeaders(entries));
    }

    private static Gen<List<HeaderEntry>> HeaderList(Gen<string> names)
    {
        var entry = GenExtensions.Zip(names, Gen.ListOf(Text()), (name, values) => new HeaderEntry(name, values.ToArray()));
        return Gen.ListOf(entry).Select(entries => entries.ToList());
    }

    private static IReadOnlyDictionary<string, string[]> ToHeaders(IEnumerable<HeaderEntry> entries)
    {
        var headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            headers[entry.Name] = entry.Values;
        }

        return headers;
    }

    private static Gen<string> RequestUri()
    {
        var host = Gen.NonEmptyListOf(Gen.Elements(HostChars.ToCharArray()))
            .Select(chars => new string(chars.ToArray()) + ".example.test");
        var segments = Gen.ListOf(Text()).Select(parts => parts.Select(Uri.EscapeDataString).ToList());
        var query = Gen.ListOf(GenExtensions.Zip(Token(), Text(), (key, value) => $"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}"));

        return GenExtensions.Zip(host, segments, query, (h, s, q) => $"https://{h}/{string.Join("/", s)}?{string.Join("&", q)}");
    }

    private static Gen<string?> Body()
    {
        return Gen.OneOf(
            Gen.Constant<string?>(null),
            Gen.Constant<string?>(string.Empty),
            Text().Select<string, string?>(text => text),
            Gen.ListOf(Gen.Elements(JsonFragments)).Select(parts => (string?)string.Concat(parts)));
    }

    private static Gen<string> Token()
    {
        return Gen.NonEmptyListOf(Gen.Elements(TokenChars.ToCharArray()))
            .Select(chars => new string(chars.ToArray()));
    }

    /// <summary>
    /// Arbitrary text with no lone surrogates: every code point is a valid Unicode scalar value.
    /// </summary>
    private static Gen<string> Text()
    {
        return Gen.ListOf(CodePoint())
            .Select(points => string.Concat(points.Select(point => char.ConvertFromUtf32(point))));
    }

    private static Gen<int> CodePoint()
    {
        return Gen.OneOf(
            Gen.Choose(0x00, 0x1F),
            Gen.Elements(SpecialChars).Select(c => (int)c),
            Gen.Choose(0x20, 0x7E),
            Gen.Choose(0x80, 0xD7FF),
            Gen.Choose(0xE000, 0xFFFF),
            Gen.Choose(0x10000, 0x10FFFF));
    }
}
