using System.Text.Json;
using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class FileCassetteStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "FileCassetteStoreTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static RecordedInteraction Interaction(string uri, string? body = null)
    {
        var requestHeaders = new Dictionary<string, string[]> { ["Accept"] = ["application/json", "text/plain"] };
        var responseHeaders = new Dictionary<string, string[]> { ["Content-Type"] = ["application/json"] };

        return new RecordedInteraction(
            new RecordedRequest("POST", uri, requestHeaders, body),
            new RecordedResponse(201, responseHeaders, "{\"ok\":true}"),
            new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ReturnsEmptyCassette()
    {
        var store = new FileCassetteStore(_directory);

        var cassette = await store.LoadAsync("Missing");

        Assert.Equal("Missing", cassette.Name);
        Assert.Empty(cassette.Interactions);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsInteractions()
    {
        var store = new FileCassetteStore(_directory);
        var recordedAt = new DateTimeOffset(2026, 10, 24, 12, 30, 45, 123, TimeSpan.Zero);
        var original = new Cassette("FetchesUser",
        [
            new RecordedInteraction(
                new RecordedRequest(
                    "POST",
                    "https://api.example.com/users",
                    new Dictionary<string, string[]> { ["Accept"] = ["application/json", "text/plain"] },
                    "{\"name\":\"Ada\"}"),
                new RecordedResponse(
                    201,
                    new Dictionary<string, string[]> { ["Set-Cookie"] = ["a=1", "b=2"], ["Content-Type"] = ["application/json"] },
                    "{\"id\":7}"),
                recordedAt),
            new RecordedInteraction(
                new RecordedRequest("GET", "https://api.example.com/users/7", new Dictionary<string, string[]>(), null),
                new RecordedResponse(201, new Dictionary<string, string[]>(), null),
                recordedAt.AddMilliseconds(456)),
        ]);

        await store.SaveAsync(original);
        var loaded = await store.LoadAsync("FetchesUser");

        Assert.Equal(2, loaded.Interactions.Count);
        for (var i = 0; i < original.Interactions.Count; i++)
        {
            AssertSameInteraction(original.Interactions[i], loaded.Interactions[i]);
        }
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsBase64Response()
    {
        var store = new FileCassetteStore(_directory);
        var original = new Cassette("Image",
        [
            new RecordedInteraction(
                new RecordedRequest("GET", "https://api.example.com/logo.png", new Dictionary<string, string[]>(), null),
                new RecordedResponse(
                    200,
                    new Dictionary<string, string[]> { ["Content-Type"] = ["image/png"] },
                    "iVBOR/8A")
                {
                    BodyEncoding = "base64",
                },
                new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero)),
        ]);

        await store.SaveAsync(original);
        var loaded = await store.LoadAsync("Image");

        AssertSameInteraction(original.Interactions[0], Assert.Single(loaded.Interactions));
    }

    private static void AssertSameInteraction(RecordedInteraction expected, RecordedInteraction actual)
    {
        // Records compare dictionary headers by reference, so compare the contents explicitly.
        Assert.Equal(expected.Request.Method, actual.Request.Method);
        Assert.Equal(expected.Request.Uri, actual.Request.Uri);
        Assert.Equal(expected.Request.Body, actual.Request.Body);
        AssertSameHeaders(expected.Request.Headers, actual.Request.Headers);
        Assert.Equal(expected.Response.StatusCode, actual.Response.StatusCode);
        Assert.Equal(expected.Response.Body, actual.Response.Body);
        Assert.Equal(expected.Response.BodyEncoding, actual.Response.BodyEncoding);
        AssertSameHeaders(expected.Response.Headers, actual.Response.Headers);
        Assert.Equal(expected.RecordedAt, actual.RecordedAt);
    }

    private static void AssertSameHeaders(
        IReadOnlyDictionary<string, string[]> expected,
        IReadOnlyDictionary<string, string[]> actual)
    {
        Assert.Equal(expected.Keys.OrderBy(k => k), actual.Keys.OrderBy(k => k));
        foreach (var (name, values) in expected)
        {
            Assert.Equal(values, actual[name]);
        }
    }

    [Fact]
    public async Task SaveAsync_WritesVersionedCamelCaseJsonFile()
    {
        var store = new FileCassetteStore(_directory);

        await store.SaveAsync(new Cassette("Shape", [Interaction("https://api.example.com/a")]));

        var json = await File.ReadAllTextAsync(Path.Combine(_directory, "Shape.json"));
        Assert.Contains("\"version\": 1", json);
        Assert.Contains("\"name\": \"Shape\"", json);
        Assert.Contains("\"interactions\"", json);
        Assert.Contains("\"statusCode\": 201", json);
    }

    [Fact]
    public async Task SaveAsync_NameWithSlashAndSpaces_WritesSanitizedFileAndKeepsOriginalName()
    {
        var store = new FileCassetteStore(_directory);
        const string name = "MyTests/GetUser(id: 5)";

        await store.SaveAsync(new Cassette(name, [Interaction("https://api.example.com/a")]));
        var loaded = await store.LoadAsync(name);

        Assert.Equal(["MyTests_GetUser(id:_5).json"], Directory.GetFiles(_directory).Select(Path.GetFileName));
        Assert.Equal(name, loaded.Name);
        Assert.Single(loaded.Interactions);
    }

    [Fact]
    public async Task SaveAsync_ExistingCassette_OverwritesAndLeavesNoTempFiles()
    {
        var store = new FileCassetteStore(_directory);
        await store.SaveAsync(new Cassette("Twice", [Interaction("https://api.example.com/old")]));

        await store.SaveAsync(new Cassette("Twice", [Interaction("https://api.example.com/new")]));

        var loaded = await store.LoadAsync("Twice");
        var single = Assert.Single(loaded.Interactions);
        Assert.Equal("https://api.example.com/new", single.Request.Uri);
        Assert.Equal(["Twice.json"], Directory.GetFiles(_directory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ReturnsEmptyCassetteWithName()
    {
        var store = new FileCassetteStore(_directory);

        var cassette = await store.LoadAsync("NeverRecorded");

        Assert.Equal("NeverRecorded", cassette.Name);
        Assert.Empty(cassette.Interactions);
    }

    [Fact]
    public async Task SaveAsync_CreatesDirectoryIfMissing()
    {
        var directory = Path.Combine(_directory, "nested", "cassettes");
        var store = new FileCassetteStore(directory);
        Assert.False(Directory.Exists(directory));

        await store.SaveAsync(new Cassette("Created", [Interaction("https://api.example.com/a")]));

        Assert.True(Directory.Exists(directory));
        Assert.True(File.Exists(Path.Combine(directory, "Created.json")));
    }

    [Fact]
    public async Task SaveAsync_OverwritesExistingFile()
    {
        var store = new FileCassetteStore(_directory);
        await store.SaveAsync(new Cassette("Shrinks", [Interaction("https://api.example.com/a"), Interaction("https://api.example.com/b")]));

        await store.SaveAsync(new Cassette("Shrinks", [Interaction("https://api.example.com/c")]));

        var loaded = await store.LoadAsync("Shrinks");
        Assert.Single(loaded.Interactions);
    }

    [Fact]
    public async Task SaveAsync_ProducesIndentedCamelCaseJson()
    {
        var store = new FileCassetteStore(_directory);
        await store.SaveAsync(new Cassette("Pretty", [Interaction("https://api.example.com/a")]));

        var json = await File.ReadAllTextAsync(Path.Combine(_directory, "Pretty.json"));

        Assert.Contains("\"interactions\"", json);
        Assert.Contains("\n", json);
        Assert.Contains("\n  \"version\"", json);
    }

    [Fact]
    public async Task LoadAsync_CorruptJson_ThrowsInvalidDataException()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, "Corrupt.json"), "{ not json");
        var store = new FileCassetteStore(_directory);

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync("Corrupt"));
        Assert.IsType<JsonException>(ex.InnerException);
        Assert.Contains(Path.Combine(_directory, "Corrupt.json"), ex.Message);
    }

    private async Task WriteRawCassetteAsync(string fileName, string json)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, fileName), json);
    }

    [Fact]
    public async Task LoadAsync_FutureVersion_ThrowsInvalidDataException()
    {
        await WriteRawCassetteAsync("Future.json", "{\"version\":2,\"name\":\"Future\",\"interactions\":[]}");
        var store = new FileCassetteStore(_directory);

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync("Future"));
        Assert.Contains(Path.Combine(_directory, "Future.json"), ex.Message);
        Assert.Contains("version 2", ex.Message);
        Assert.Contains("upgrade HttpClientRecorder", ex.Message);
    }

    [Fact]
    public async Task LoadAsync_NameCollision_Throws()
    {
        var store = new FileCassetteStore(_directory);
        await store.SaveAsync(new Cassette("a b", [Interaction("https://api.example.com/a")]));

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync("a_b"));
        Assert.Contains("'a b'", ex.Message);
        Assert.Contains("'a_b'", ex.Message);
    }

    [Fact]
    public async Task LoadAsync_HeadersAreCaseInsensitive()
    {
        var store = new FileCassetteStore(_directory);
        await store.SaveAsync(new Cassette("Headers", [Interaction("https://api.example.com/a")]));

        var loaded = Assert.Single((await store.LoadAsync("Headers")).Interactions);

        Assert.Equal(["application/json", "text/plain"], loaded.Request.Headers["accept"]);
        Assert.Equal(["application/json"], loaded.Response.Headers["content-type"]);
    }

    [Fact]
    public async Task LoadAsync_NullInteraction_ThrowsWithIndex()
    {
        await WriteRawCassetteAsync("Nulls.json", "{\"version\":1,\"name\":\"Nulls\",\"interactions\":[null]}");
        var store = new FileCassetteStore(_directory);

        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync("Nulls"));
        Assert.Contains("index 0", ex.Message);
    }

    [Fact]
    public async Task LoadAsync_NullInteractionsList_Throws()
    {
        await WriteRawCassetteAsync("NullList.json", "{\"version\":1,\"name\":\"NullList\",\"interactions\":null}");
        var store = new FileCassetteStore(_directory);

        await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync("NullList"));
    }

    [Fact]
    public void Constructor_EmptyDirectory_Throws()
    {
        Assert.Throws<ArgumentException>(() => new FileCassetteStore(""));
    }

    [Fact]
    public void Constructor_RelativeDirectory_ExposesFullPath()
    {
        var store = new FileCassetteStore("relative-cassettes");

        Assert.Equal(Path.GetFullPath("relative-cassettes"), store.Directory);
    }

    [Fact]
    public async Task LoadAsync_NameWithPathSeparator_StaysInsideDirectory()
    {
        // CassetteNameSanitizer exists, so separators and ".." are sanitized rather than rejected.
        var directory = Path.Combine(_directory, "cassettes");
        var store = new FileCassetteStore(directory);
        const string name = "../../escaped/name";

        await store.SaveAsync(new Cassette(name, [Interaction("https://api.example.com/a")]));

        var file = Assert.Single(Directory.GetFiles(directory));
        Assert.Equal(store.Directory, Path.GetDirectoryName(Path.GetFullPath(file)));
        var loaded = await store.LoadAsync(name);
        Assert.Single(loaded.Interactions);
    }

    [Fact]
    public async Task SaveAsync_NullCassette_ThrowsArgumentNullException()
    {
        var store = new FileCassetteStore(_directory);

        await Assert.ThrowsAsync<ArgumentNullException>(() => store.SaveAsync(null!));
    }

    [Fact]
    public async Task SaveAsync_WhitespaceName_ThrowsArgumentException()
    {
        var store = new FileCassetteStore(_directory);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(new Cassette("   ")));
    }
}
