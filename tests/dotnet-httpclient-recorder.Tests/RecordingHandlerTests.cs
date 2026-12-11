using System.Collections.Concurrent;
using System.Net;
using HttpClientRecorder;
using HttpClientRecorder.Tests.Helpers;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerTests
{
    private const string UserUri = "https://api.example.com/users/1";
    private const string UserBody = "{\"id\":1}";

    [Fact]
    public void Constructor_RejectsEmptyCassetteName()
    {
        Assert.Throws<ArgumentException>(() => new RecordingHandler(""));
    }

    [Fact]
    public void Constructor_WithoutStore_UsesFileCassetteStore()
    {
        using var handler = new RecordingHandler("FetchesUser");

        Assert.IsType<FileCassetteStore>(handler.Store);
    }

    [Fact]
    public void Options_DefaultModeIsOnce()
    {
        var options = new RecorderOptions();
        Assert.Equal(RecordMode.Once, options.Mode);
    }

    [Fact]
    public void Options_RedactsAuthorizationByDefault()
    {
        var options = new RecorderOptions();
        Assert.Contains("authorization", options.RedactedRequestHeaders);
    }

    [Fact]
    public void Constructor_NullStore_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingHandler("FetchesUser", new RecorderOptions(), null!));
    }

    [Fact]
    public void Constructor_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingHandler("FetchesUser", null!, new InMemoryCassetteStore()));
    }

    [Fact]
    public void Constructor_WhitespaceName_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new RecordingHandler("   ", new RecorderOptions(), new InMemoryCassetteStore()));
        Assert.Throws<ArgumentException>(() => new RecordingHandler("\t"));
    }

    [Fact]
    public async Task FlushAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var handler = new RecordingHandler("FetchesUser", new RecorderOptions(), new InMemoryCassetteStore());
        handler.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => handler.FlushAsync());
    }

    [Fact]
    public async Task Dispose_StoreThrowsInvalidOperation_DoesNotThrow()
    {
        var store = new SaveSpyStore(_ => throw new InvalidOperationException("store unavailable"));
        var handler = OnceHandler(store);
        await RecordOneRequestAsync(handler);

        var exception = Record.Exception(() => handler.Dispose());

        Assert.Null(exception);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task DisposeAsync_StoreThrows_PropagatesException()
    {
        var store = new SaveSpyStore(_ => throw new InvalidOperationException("store unavailable"));
        var handler = OnceHandler(store);
        await RecordOneRequestAsync(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.DisposeAsync().AsTask());
    }

    [Fact]
    public async Task DisposeAsync_RecordedInteraction_SavedOnce()
    {
        var store = new SaveSpyStore();
        var handler = OnceHandler(store);
        await RecordOneRequestAsync(handler);

        await handler.DisposeAsync();
        handler.Dispose();

        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task Dispose_UnderSingleThreadedSynchronizationContext_DoesNotDeadlock()
    {
        var store = new SaveSpyStore(async ct => await Task.Yield());
        var handler = OnceHandler(store);
        await RecordOneRequestAsync(handler);

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new SingleThreadSynchronizationContext());
            try
            {
                handler.Dispose();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
        };

        thread.Start();
        var completed = thread.Join(TimeSpan.FromSeconds(5));

        Assert.True(completed, "Dispose did not complete: the flush deadlocked on the synchronization context.");
        Assert.Null(failure);
        Assert.Equal(1, store.SaveCount);
    }

    private static HttpResponseMessage UserResponse(HttpRequestMessage _) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(UserBody),
    };

    private static RecordingHandler OnceHandler(ICassetteStore store) =>
        new("FetchesUser", new RecorderOptions { Mode = RecordMode.Once }, store)
        {
            InnerHandler = new CountingHandler(UserResponse),
        };

    private static async Task RecordOneRequestAsync(RecordingHandler handler)
    {
        using var client = new HttpClient(handler, disposeHandler: false);
        using var response = await client.GetAsync(UserUri);
    }

    /// <summary>
    /// Wraps <see cref="InMemoryCassetteStore"/>, counts <see cref="SaveAsync"/> calls and runs an optional action on each save.
    /// </summary>
    private sealed class SaveSpyStore : ICassetteStore
    {
        private readonly InMemoryCassetteStore _inner = new();
        private readonly Func<CancellationToken, Task>? _onSave;
        private int _saveCount;

        public SaveSpyStore(Func<CancellationToken, Task>? onSave = null)
        {
            _onSave = onSave;
        }

        public int SaveCount => Volatile.Read(ref _saveCount);

        public Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default) =>
            _inner.LoadAsync(name, cancellationToken);

        public async Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _saveCount);

            if (_onSave is not null)
            {
                await _onSave(cancellationToken).ConfigureAwait(false);
            }

            await _inner.SaveAsync(cassette, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Synchronization context whose posted work is queued and never pumped, mimicking a UI thread that is blocked
    /// in a synchronous call. Any continuation that needs this context can therefore never run.
    /// </summary>
    private sealed class SingleThreadSynchronizationContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));
    }
}
