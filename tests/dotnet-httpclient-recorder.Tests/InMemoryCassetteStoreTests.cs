using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class InMemoryCassetteStoreTests
{
    private static RecordedInteraction Interaction(string uri, string? body = null)
    {
        var requestHeaders = new Dictionary<string, string[]> { ["Accept"] = ["application/json"] };
        var responseHeaders = new Dictionary<string, string[]> { ["Content-Type"] = ["application/json"] };

        return new RecordedInteraction(
            new RecordedRequest("GET", uri, requestHeaders, body),
            new RecordedResponse(200, responseHeaders, "{\"ok\":true}"),
            new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task LoadAsync_UnknownName_ReturnsEmptyCassette()
    {
        var store = new InMemoryCassetteStore();

        var cassette = await store.LoadAsync("Unknown");

        Assert.Equal("Unknown", cassette.Name);
        Assert.Empty(cassette.Interactions);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_ReturnsSameInteractions()
    {
        var store = new InMemoryCassetteStore();
        var source = new Cassette("Saved");
        source.Add(Interaction("https://example.test/a"));
        source.Add(Interaction("https://example.test/b", "payload"));

        await store.SaveAsync(source);
        var loaded = await store.LoadAsync("Saved");

        Assert.Equal("Saved", loaded.Name);
        Assert.Equal(source.Interactions, loaded.Interactions);
    }

    [Fact]
    public async Task LoadAsync_ReturnsIndependentCopy()
    {
        var store = new InMemoryCassetteStore();
        var source = new Cassette("Copy");
        source.Add(Interaction("https://example.test/a"));
        await store.SaveAsync(source);

        var loaded = await store.LoadAsync("Copy");
        loaded.Add(Interaction("https://example.test/b"));

        Assert.Equal(2, loaded.Interactions.Count);
        Assert.Single(store.Get("Copy"));
    }

    [Fact]
    public async Task SaveAsync_SameNameTwice_ReplacesPrevious()
    {
        var store = new InMemoryCassetteStore();
        var first = new Cassette("Replace");
        first.Add(Interaction("https://example.test/first"));
        first.Add(Interaction("https://example.test/first-2"));
        await store.SaveAsync(first);

        var second = new Cassette("Replace");
        second.Add(Interaction("https://example.test/second"));
        await store.SaveAsync(second);

        var loaded = await store.LoadAsync("Replace");
        var single = Assert.Single(loaded.Interactions);
        Assert.Equal("https://example.test/second", single.Request.Uri);
    }

    [Fact]
    public async Task Contains_AfterSave_True_BeforeSave_False()
    {
        var store = new InMemoryCassetteStore();

        Assert.False(store.Contains("Presence"));

        await store.SaveAsync(new Cassette("Presence"));

        Assert.True(store.Contains("Presence"));
    }

    [Fact]
    public void Get_UnknownName_ThrowsKeyNotFoundException()
    {
        var store = new InMemoryCassetteStore();

        Assert.Throws<KeyNotFoundException>(() => store.Get("Missing"));
    }

    [Fact]
    public async Task SaveAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var store = new InMemoryCassetteStore();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => store.SaveAsync(new Cassette("Cancelled"), cts.Token));

        Assert.False(store.Contains("Cancelled"));
    }
}
