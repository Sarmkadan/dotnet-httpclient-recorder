using System.Net;
using System.Net.Http.Headers;
using HttpClientRecorder.Tests.Helpers;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerRecordTests
{
    private const string OnceCassette = "once";
    private const string RecordCassette = "record";
    private const string UserUri = "https://api.example.com/users/1";
    private const string UserBody = "{\"id\":1}";

    private static RecordedInteraction Interaction(string uri) => new(
        new RecordedRequest("GET", uri, new Dictionary<string, string[]>(), null),
        new RecordedResponse(200, new Dictionary<string, string[]>(), "{\"stale\":true}"),
        DateTimeOffset.UnixEpoch);

    private static HttpResponseMessage UserResponse(HttpRequestMessage _) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(UserBody),
    };

    [Fact]
    public async Task SendAsync_Once_EmptyCassette_CallsInnerAndRecords()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);
        await handler.FlushAsync();

        Assert.Equal(1, inner.CallCount);
        var interactions = store.Get(OnceCassette);
        var recorded = Assert.Single(interactions);
        Assert.Equal(UserUri, recorded.Request.Uri);
        Assert.Equal(UserBody, recorded.Response.Body);
    }

    [Fact]
    public async Task SendAsync_Once_SecondIdenticalRequest_ServedFromCassette()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var first = await client.GetAsync(UserUri);
        using var second = await client.GetAsync(UserUri);

        Assert.Equal(1, inner.CallCount);
        Assert.Equal(UserBody, await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SendAsync_Once_ResponseBodyStillReadableByCaller()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(UserBody, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SendAsync_Once_RedactsAuthorizationInStoredRequest()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, UserUri)
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", "x") },
        };

        using var response = await client.SendAsync(request);
        await handler.FlushAsync();

        var stored = Assert.Single(store.Get(OnceCassette)).Request.Headers;
        Assert.DoesNotContain(stored.Keys, key => string.Equals(key, "Authorization", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SendAsync_Record_ExistingCassette_IsOverwritten()
    {
        var store = new InMemoryCassetteStore();
        await store.SaveAsync(new Cassette(RecordCassette, new[]
        {
            Interaction("https://api.example.com/a"),
            Interaction("https://api.example.com/b"),
            Interaction("https://api.example.com/c"),
        }));
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(RecordCassette, new RecorderOptions { Mode = RecordMode.Record }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);
        await handler.FlushAsync();

        var recorded = Assert.Single(store.Get(RecordCassette));
        Assert.Equal(UserUri, recorded.Request.Uri);
    }

    [Fact]
    public async Task SendAsync_Record_AlwaysCallsInner()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(RecordCassette, new RecorderOptions { Mode = RecordMode.Record }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        using var first = await client.GetAsync(UserUri);
        using var second = await client.GetAsync(UserUri);

        Assert.Equal(2, inner.CallCount);
    }

    [Fact]
    public async Task FlushAsync_NothingRecorded_DoesNotSave()
    {
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(UserResponse);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };

        await handler.FlushAsync();

        Assert.False(store.Contains(OnceCassette));
    }

    [Fact]
    public async Task RecordAsync_ResponseReadThrows_DisposesResponse()
    {
        var content = new ThrowingContent();
        var store = new InMemoryCassetteStore();
        var inner = new CountingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var client = new HttpClient(handler);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(UserUri));

        Assert.IsType<IOException>(exception.InnerException);
        Assert.True(content.IsDisposed);
    }

    [Fact]
    public async Task RecordAsync_TokenCancelledAfterInnerReturns_StillRecords()
    {
        using var cancellation = new CancellationTokenSource();
        var store = new InMemoryCassetteStore();
        var inner = new CancellingHandler(cancellation);
        using var handler = new RecordingHandler(OnceCassette, new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = inner,
        };
        using var invoker = new HttpMessageInvoker(handler);

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, UserUri), cancellation.Token);
        await handler.FlushAsync();

        Assert.Single(store.Get(OnceCassette));
    }

    private sealed class ThrowingContent : HttpContent
    {
        public bool IsDisposed { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.FromException(new IOException("Connection reset while reading the body."));

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class CancellingHandler : HttpMessageHandler
    {
        private readonly CancellationTokenSource _cancellation;

        public CancellingHandler(CancellationTokenSource cancellation)
        {
            _cancellation = cancellation;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _cancellation.Cancel();

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(UserBody) });
        }
    }
}
