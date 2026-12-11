using System.Globalization;
using System.Net;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerConcurrencyTests
{
    private const string CassetteName = "concurrency";
    private const string UserUri = "https://api.example.com/users/1";
    private const int Rounds = 5;
    private static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Once_50ParallelDistinctRequests_AllRecorded()
    {
        const int count = 50;

        for (var round = 0; round < Rounds; round++)
        {
            var inMemory = new InMemoryCassetteStore();
            var store = new DelayedStore(inMemory);
            var inner = new JitteredInnerHandler();
            using var handler = CreateHandler(RecordMode.Once, store, inner);
            using var client = new HttpClient(handler);

            await Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(() => GetAsync(client, ItemUri(i)))));
            await handler.FlushAsync();

            var recorded = inMemory.Get(CassetteName);
            Assert.Equal(count, recorded.Count);
            Assert.Equal(count, recorded.Select(r => r.Request.Uri).Distinct().Count());
            Assert.Equal(count, inner.CallCount);
            Assert.Equal(1, store.LoadCount);
        }
    }

    [Fact]
    public async Task Replay_ConsumeInteractions_100ParallelIdenticalRequests_EachInteractionServedOnce()
    {
        const int count = 100;

        for (var round = 0; round < Rounds; round++)
        {
            var inMemory = new InMemoryCassetteStore();
            await inMemory.SaveAsync(new Cassette(CassetteName, Enumerable.Range(0, count).Select(i => Seed(UserUri, i.ToString(CultureInfo.InvariantCulture)))));
            var store = new DelayedStore(inMemory);
            var inner = new JitteredInnerHandler();
            var options = new RecorderOptions { Mode = RecordMode.Replay, ConsumeInteractions = true };
            using var handler = new RecordingHandler(CassetteName, options, store)
            {
                InnerHandler = inner,
            };
            using var client = new HttpClient(handler);

            var bodies = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => Task.Run(() => GetBodyAsync(client, UserUri))));

            var served = bodies.Select(b => int.Parse(b, CultureInfo.InvariantCulture)).Order().ToArray();
            Assert.Equal(Enumerable.Range(0, count).ToArray(), served);
            Assert.Equal(0, inner.CallCount);
        }
    }

    [Fact]
    public async Task Replay_ConsumeInteractions_101stRequestThrowsMiss()
    {
        const int count = 100;

        for (var round = 0; round < Rounds; round++)
        {
            var inMemory = new InMemoryCassetteStore();
            await inMemory.SaveAsync(new Cassette(CassetteName, Enumerable.Range(0, count).Select(i => Seed(UserUri, i.ToString(CultureInfo.InvariantCulture)))));
            var store = new DelayedStore(inMemory);
            var inner = new JitteredInnerHandler();
            var options = new RecorderOptions { Mode = RecordMode.Replay, ConsumeInteractions = true };
            using var handler = new RecordingHandler(CassetteName, options, store)
            {
                InnerHandler = inner,
            };
            using var client = new HttpClient(handler);

            var outcomes = await Task.WhenAll(Enumerable.Range(0, count + 1).Select(_ => Task.Run(() => TryGetAsync(client, UserUri))));

            Assert.Equal(count, outcomes.Count(served => served));
            Assert.Equal(1, outcomes.Count(served => !served));
            Assert.Equal(0, inner.CallCount);
        }
    }

    [Fact]
    public async Task Record_ParallelRequests_ResetHappensOnce()
    {
        const int count = 20;

        for (var round = 0; round < Rounds; round++)
        {
            var inMemory = new InMemoryCassetteStore();
            await inMemory.SaveAsync(new Cassette(CassetteName, Enumerable.Range(0, 5).Select(i => Seed($"https://api.example.com/old/{i}", "old"))));
            var store = new DelayedStore(inMemory);
            var inner = new JitteredInnerHandler();
            using var handler = CreateHandler(RecordMode.Record, store, inner);
            using var client = new HttpClient(handler);

            await Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(() => GetAsync(client, ItemUri(i)))));
            await handler.FlushAsync();

            var recorded = inMemory.Get(CassetteName);
            Assert.Equal(count, recorded.Count);
            Assert.Equal(count, recorded.Select(r => r.Request.Uri).Distinct().Count());
            Assert.DoesNotContain(recorded, r => r.Request.Uri.Contains("/old/", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Flush_WhileRequestsInFlight_NoInteractionLost()
    {
        const int count = 20;

        for (var round = 0; round < Rounds; round++)
        {
            var inMemory = new InMemoryCassetteStore();
            var store = new DelayedStore(inMemory);
            var inner = new JitteredInnerHandler(barrierSize: count);
            using var handler = CreateHandler(RecordMode.Once, store, inner);
            using var client = new HttpClient(handler);

            var requests = Enumerable.Range(0, count).Select(i => Task.Run(() => GetAsync(client, ItemUri(i)))).ToArray();
            await inner.AllArrived.WaitAsync(BarrierTimeout);

            // Flushes issued while every request is still blocked in the inner handler.
            var flushes = Task.Run(async () =>
            {
                for (var i = 0; i < 10; i++)
                {
                    await handler.FlushAsync();
                    await Task.Delay(Random.Shared.Next(0, 3));
                }
            });

            inner.Release();
            await Task.WhenAll(requests);
            await flushes;
            await handler.FlushAsync();

            var recorded = inMemory.Get(CassetteName);
            Assert.Equal(count, recorded.Count);
            Assert.Equal(count, recorded.Select(r => r.Request.Uri).Distinct().Count());
            Assert.False(handler.HasUnsavedInteractions);
        }
    }

    private static string ItemUri(int index) => $"https://api.example.com/items/{index}";

    private static RecordedInteraction Seed(string uri, string body) => new(
        new RecordedRequest("GET", uri, new Dictionary<string, string[]>(), null),
        new RecordedResponse(200, new Dictionary<string, string[]>(), body),
        DateTimeOffset.UnixEpoch);

    private static RecordingHandler CreateHandler(RecordMode mode, ICassetteStore store, HttpMessageHandler inner) =>
        new(CassetteName, new RecorderOptions { Mode = mode }, store)
        {
            InnerHandler = inner,
        };

    private static async Task GetAsync(HttpClient client, string uri)
    {
        using var response = await client.GetAsync(uri);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<string> GetBodyAsync(HttpClient client, string uri)
    {
        using var response = await client.GetAsync(uri);

        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<bool> TryGetAsync(HttpClient client, string uri)
    {
        try
        {
            using var response = await client.GetAsync(uri);

            return true;
        }
        catch (CassetteMissException)
        {
            return false;
        }
    }

    /// <summary>
    /// Inner handler that answers 200 with the request path after a random delay of 0-5 ms. When a barrier size is
    /// set, each request blocks until <see cref="Release"/> is called, and <see cref="AllArrived"/> completes once
    /// that many requests have arrived.
    /// </summary>
    private sealed class JitteredInnerHandler : HttpMessageHandler
    {
        private readonly int _barrierSize;
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _callCount;

        public JitteredInnerHandler(int barrierSize = 0)
        {
            _barrierSize = barrierSize;
            if (barrierSize == 0)
            {
                _release.TrySetResult();
            }
        }

        public int CallCount => Volatile.Read(ref _callCount);

        public Task AllArrived => _allArrived.Task;

        public void Release() => _release.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var arrived = Interlocked.Increment(ref _callCount);
            if (_barrierSize > 0 && arrived == _barrierSize)
            {
                _allArrived.TrySetResult();
            }

            await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(Random.Shared.Next(0, 6), cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath),
            };
        }
    }

    /// <summary>
    /// Store wrapper that counts <see cref="LoadAsync"/> calls and adds a random delay of 0-5 ms to loads and saves.
    /// </summary>
    private sealed class DelayedStore : ICassetteStore
    {
        private readonly ICassetteStore _inner;
        private int _loadCount;

        public DelayedStore(ICassetteStore inner)
        {
            _inner = inner;
        }

        public int LoadCount => Volatile.Read(ref _loadCount);

        public async Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _loadCount);
            await Task.Delay(Random.Shared.Next(0, 6), cancellationToken).ConfigureAwait(false);

            return await _inner.LoadAsync(name, cancellationToken).ConfigureAwait(false);
        }

        public async Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Random.Shared.Next(0, 6), cancellationToken).ConfigureAwait(false);
            await _inner.SaveAsync(cassette, cancellationToken).ConfigureAwait(false);
        }
    }
}
