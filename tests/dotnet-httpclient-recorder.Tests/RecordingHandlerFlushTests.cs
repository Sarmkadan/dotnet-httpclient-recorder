using System.Net;
using HttpClientRecorder.Tests.Helpers;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerFlushTests
{
    private const string CassetteName = "flush";
    private const string UserUri = "https://api.example.com/users/1";
    private const string OrdersUri = "https://api.example.com/orders/1";
    private const string ProductsUri = "https://api.example.com/products/1";
    private const string UserBody = "{\"id\":1}";

    private static RecordedInteraction Seed(string uri) => new(
        new RecordedRequest("GET", uri, new Dictionary<string, string[]>(), null),
        new RecordedResponse(200, new Dictionary<string, string[]>(), "{\"seeded\":true}"),
        DateTimeOffset.UnixEpoch);

    private static HttpResponseMessage UserResponse(HttpRequestMessage _) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(UserBody),
    };

    private static RecordingHandler CreateHandler(RecordMode mode, ICassetteStore store, HttpMessageHandler inner) =>
        new(CassetteName, new RecorderOptions { Mode = mode }, store)
        {
            InnerHandler = inner,
        };

    [Fact]
    public void HasUnsavedInteractions_BeforeAnyRequest_False()
    {
        using var handler = CreateHandler(RecordMode.Once, new InMemoryCassetteStore(), new CountingHandler(UserResponse));

        Assert.False(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task HasUnsavedInteractions_Once_AfterMiss_True()
    {
        var inner = new CountingHandler(UserResponse);
        using var handler = CreateHandler(RecordMode.Once, new InMemoryCassetteStore(), inner);
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(1, inner.CallCount);
        Assert.True(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task HasUnsavedInteractions_AfterFlush_False()
    {
        var inner = new CountingHandler(UserResponse);
        using var handler = CreateHandler(RecordMode.Once, new InMemoryCassetteStore(), inner);
        using var client = new HttpClient(handler);
        using var response = await client.GetAsync(UserUri);

        await handler.FlushAsync();

        Assert.False(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task HasUnsavedInteractions_Once_AfterHitOnly_False()
    {
        var store = new InMemoryCassetteStore();
        await store.SaveAsync(new Cassette(CassetteName, new[] { Seed(UserUri) }));
        var inner = new CountingHandler(UserResponse);
        using var handler = CreateHandler(RecordMode.Once, store, inner);
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(0, inner.CallCount);
        Assert.False(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task HasUnsavedInteractions_Replay_AlwaysFalse()
    {
        var store = new InMemoryCassetteStore();
        await store.SaveAsync(new Cassette(CassetteName, new[] { Seed(UserUri) }));
        var inner = new CountingHandler(UserResponse);
        using var handler = CreateHandler(RecordMode.Replay, store, inner);
        using var client = new HttpClient(handler);

        Assert.False(handler.HasUnsavedInteractions);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(0, inner.CallCount);
        Assert.False(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task HasUnsavedInteractions_Passthrough_AlwaysFalse()
    {
        var inner = new CountingHandler(UserResponse);
        using var handler = CreateHandler(RecordMode.Passthrough, new InMemoryCassetteStore(), inner);
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(UserUri);

        Assert.Equal(1, inner.CallCount);
        Assert.False(handler.HasUnsavedInteractions);
    }

    [Fact]
    public async Task FlushAsync_Twice_SavesOnce()
    {
        var store = new CountingStore(new InMemoryCassetteStore());
        using var handler = CreateHandler(RecordMode.Once, store, new CountingHandler(UserResponse));
        using var client = new HttpClient(handler);
        using var response = await client.GetAsync(UserUri);

        await handler.FlushAsync();
        await handler.FlushAsync();

        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task FlushAsync_RecordAfterFlush_SavesAgain()
    {
        var inMemory = new InMemoryCassetteStore();
        var store = new CountingStore(inMemory);
        using var handler = CreateHandler(RecordMode.Record, store, new CountingHandler(UserResponse));
        using var client = new HttpClient(handler);

        using var first = await client.GetAsync(UserUri);
        await handler.FlushAsync();
        using var second = await client.GetAsync(OrdersUri);
        await handler.FlushAsync();

        Assert.Equal(2, store.SaveCount);
        Assert.Equal(2, inMemory.Get(CassetteName).Count);
    }

    [Fact]
    public async Task FlushAsync_Record_NoRequests_DoesNotOverwriteExisting()
    {
        var inMemory = new InMemoryCassetteStore();
        await inMemory.SaveAsync(new Cassette(CassetteName, new[] { Seed(UserUri) }));
        using var handler = CreateHandler(RecordMode.Record, inMemory, new CountingHandler(UserResponse));

        await handler.FlushAsync();

        Assert.Single(inMemory.Get(CassetteName));
    }

    [Fact]
    public async Task FlushAsync_Record_TwoRequests_ReplacesSeededCassette()
    {
        var inMemory = new InMemoryCassetteStore();
        await inMemory.SaveAsync(new Cassette(CassetteName, new[]
        {
            Seed("https://api.example.com/a"),
            Seed("https://api.example.com/b"),
            Seed("https://api.example.com/c"),
        }));
        using var handler = CreateHandler(RecordMode.Record, inMemory, new CountingHandler(UserResponse));
        using var client = new HttpClient(handler);
        using var first = await client.GetAsync(UserUri);
        using var second = await client.GetAsync(OrdersUri);

        await handler.FlushAsync();

        Assert.Equal(2, inMemory.Get(CassetteName).Count);
    }

    [Fact]
    public async Task FlushAsync_CustomICassetteStoreReturningNonCassette_AlwaysSaves()
    {
        var store = new CountingStore(new InMemoryCassetteStore(), name => new PlainCassette(name, new[] { Seed(UserUri) }));
        using var handler = CreateHandler(RecordMode.Once, store, new CountingHandler(UserResponse));
        using var client = new HttpClient(handler);
        using var response = await client.GetAsync(UserUri);

        Assert.True(handler.HasUnsavedInteractions);

        await handler.FlushAsync();
        Assert.Equal(1, store.SaveCount);
        Assert.True(handler.HasUnsavedInteractions);

        await handler.FlushAsync();
        Assert.Equal(2, store.SaveCount);
    }

    [Fact]
    public async Task FlushAsync_CancelledToken_ThrowsAndStaysDirty()
    {
        var store = new CountingStore(new InMemoryCassetteStore());
        using var handler = CreateHandler(RecordMode.Once, store, new CountingHandler(UserResponse));
        using var client = new HttpClient(handler);
        using var response = await client.GetAsync(UserUri);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handler.FlushAsync(cancellation.Token));

        Assert.Equal(0, store.SaveCount);
        Assert.True(handler.HasUnsavedInteractions);

        await handler.FlushAsync();

        Assert.Equal(1, store.SaveCount);
        Assert.False(handler.HasUnsavedInteractions);
    }

    /// <summary>
    /// Store wrapper that counts <see cref="SaveAsync"/> calls and optionally supplies the loaded cassette.
    /// </summary>
    private sealed class CountingStore : ICassetteStore
    {
        private readonly ICassetteStore _inner;
        private readonly Func<string, ICassette>? _load;
        private int _saveCount;

        public CountingStore(ICassetteStore inner, Func<string, ICassette>? load = null)
        {
            _inner = inner;
            _load = load;
        }

        public int SaveCount => Volatile.Read(ref _saveCount);

        public Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default) =>
            _load is null
                ? _inner.LoadAsync(name, cancellationToken)
                : Task.FromResult(_load(name));

        public Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _saveCount);

            return _inner.SaveAsync(cassette, cancellationToken);
        }
    }

    /// <summary>
    /// An <see cref="ICassette"/> that is not a <see cref="Cassette"/>, so the handler cannot read its dirty state.
    /// </summary>
    private sealed class PlainCassette : ICassette
    {
        private readonly Cassette _inner;

        public PlainCassette(string name, IEnumerable<RecordedInteraction> interactions)
        {
            _inner = new Cassette(name, interactions);
        }

        public string Name => _inner.Name;

        public IReadOnlyList<RecordedInteraction> Interactions => _inner.Interactions;

        public void Add(RecordedInteraction interaction) => _inner.Add(interaction);

        public RecordedInteraction? Find(RecordedRequest request, IRequestMatcher matcher) =>
            _inner.Find(request, matcher);
    }
}
