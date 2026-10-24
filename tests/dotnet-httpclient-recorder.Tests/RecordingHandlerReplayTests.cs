using System.Net;
using HttpClientRecorder.Tests.Helpers;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerReplayTests
{
    private const string CassetteName = "replay";
    private const string UserUri = "https://api.example.com/users/1";

    private static RecordedInteraction UserInteraction() => new(
        new RecordedRequest("GET", UserUri, new Dictionary<string, string[]>(), null),
        new RecordedResponse(200, new Dictionary<string, string[]>(), "{\"id\":1}"),
        DateTimeOffset.UnixEpoch);

    private static async Task<InMemoryCassetteStore> SeededStoreAsync()
    {
        var store = new InMemoryCassetteStore();
        await store.SaveAsync(new Cassette(CassetteName, new[] { UserInteraction() }));

        return store;
    }

    [Fact]
    public async Task SendAsync_Replay_MatchFound_ReturnsRecordedResponseWithoutCallingInner()
    {
        var store = await SeededStoreAsync();
        var inner = new CountingHandler();
        using var handler = new RecordingHandler(CassetteName, new RecorderOptions { Mode = RecordMode.Replay }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(0, inner.CallCount);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"id\":1}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SendAsync_Replay_NoMatch_ThrowsCassetteMissException()
    {
        var store = await SeededStoreAsync();
        var inner = new CountingHandler();
        using var handler = new RecordingHandler(CassetteName, new RecorderOptions { Mode = RecordMode.Replay }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);
        const string liveUri = "https://api.example.com/users/2";

        var ex = await Assert.ThrowsAsync<CassetteMissException>(() => client.GetAsync(liveUri));

        Assert.Equal(liveUri, ex.Request.Uri);
        Assert.Equal(CassetteName, ex.CassetteName);
        Assert.Equal(0, inner.CallCount);
    }

    [Fact]
    public async Task SendAsync_Replay_DifferentMethod_Throws()
    {
        var store = await SeededStoreAsync();
        var inner = new CountingHandler();
        using var handler = new RecordingHandler(CassetteName, new RecorderOptions { Mode = RecordMode.Replay }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        var ex = await Assert.ThrowsAsync<CassetteMissException>(
            () => client.SendAsync(new HttpRequestMessage(HttpMethod.Post, UserUri)));

        Assert.Equal("POST", ex.Request.Method);
        Assert.Equal(0, inner.CallCount);
    }

    [Fact]
    public async Task SendAsync_Passthrough_CallsInnerAndDoesNotTouchStore()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler();
        using var handler = new RecordingHandler("x", new RecorderOptions { Mode = RecordMode.Passthrough }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);
        await handler.FlushAsync();

        Assert.Equal(1, inner.CallCount);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(store.Contains("x"));
    }

    [Fact]
    public async Task SendAsync_Replay_ConsumeInteractions_SecondIdenticalRequestThrows()
    {
        var store = await SeededStoreAsync();
        var inner = new CountingHandler();
        var options = new RecorderOptions { Mode = RecordMode.Replay, ConsumeInteractions = true };
        using var handler = new RecordingHandler(CassetteName, options, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var first = await client.GetAsync(UserUri);
        var ex = await Assert.ThrowsAsync<CassetteMissException>(() => client.GetAsync(UserUri));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(UserUri, ex.Request.Uri);
        Assert.Equal(0, inner.CallCount);
    }
}
