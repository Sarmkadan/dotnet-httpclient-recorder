namespace HttpClientRecorder;

/// <summary>
/// A <see cref="DelegatingHandler"/> that records outgoing HTTP interactions to a cassette
/// and replays them on subsequent runs according to <see cref="RecorderOptions.Mode"/>.
/// </summary>
/// <example>
/// <code>
/// var handler = new RecordingHandler("MyTest_FetchesUser", new RecorderOptions { Mode = RecordMode.Once })
/// {
///     InnerHandler = new HttpClientHandler(),
/// };
/// var client = new HttpClient(handler);
/// </code>
/// </example>
public sealed class RecordingHandler : DelegatingHandler, IAsyncDisposable
{
    private readonly string _cassetteName;
    private readonly RecorderOptions _options;
    private readonly ICassetteStore _store;
    private readonly IRequestMatcher _matcher;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ICassette? _cassette;
    private bool _recordReset;
    private bool _disposed;
    private bool _skipDisposeFlush;

    /// <summary>
    /// Creates a handler backed by the default file-system cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options. Defaults are used when <c>null</c>.</param>
    public RecordingHandler(string cassetteName, RecorderOptions? options = null)
        : this(cassetteName, options ?? new RecorderOptions(), DefaultStore(options))
    {
    }

    /// <summary>
    /// Creates a handler with an explicit cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options.</param>
    /// <param name="store">Cassette persistence backend. Must not be <c>null</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="cassetteName"/> is <c>null</c>, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="store"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> fails <see cref="RecorderOptionsValidator.Validate"/>.</exception>
    public RecordingHandler(string cassetteName, RecorderOptions options, ICassetteStore store)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cassetteName);
        ArgumentNullException.ThrowIfNull(options);
        RecorderOptionsValidator.Validate(options);
        ArgumentNullException.ThrowIfNull(store);

        _cassetteName = cassetteName;
        _options = options;
        _store = store;
        _matcher = _options.Matcher ?? new DefaultRequestMatcher(_options);
    }

    private static ICassetteStore DefaultStore(RecorderOptions? options) =>
        new FileCassetteStore((options ?? new RecorderOptions()).CassetteDirectory);

    /// <summary>
    /// The cassette name this handler operates on.
    /// </summary>
    public string CassetteName => _cassetteName;

    /// <summary>
    /// The active options.
    /// </summary>
    public RecorderOptions Options => _options;

    /// <summary>
    /// The cassette store this handler loads from and saves to.
    /// </summary>
    public ICassetteStore Store => _store;

    /// <summary>
    /// <c>true</c> if <see cref="FlushAsync"/> would currently write to the store: a cassette has been loaded,
    /// the mode persists (not <see cref="RecordMode.Passthrough"/> or <see cref="RecordMode.Replay"/>), and the
    /// cassette has changes not yet saved. A cassette that is not a <see cref="Cassette"/> is always treated as unsaved.
    /// </summary>
    public bool HasUnsavedInteractions
    {
        get
        {
            if (_cassette is null || !PersistsCassette)
            {
                return false;
            }

            return _cassette is not Cassette cassette || cassette.IsDirty;
        }
    }

    private bool PersistsCassette =>
        _options.Mode is not (RecordMode.Passthrough or RecordMode.Replay);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri is null || !request.RequestUri.IsAbsoluteUri)
        {
            throw new InvalidOperationException("RequestUri must be absolute");
        }

        switch (_options.Mode)
        {
            case RecordMode.Passthrough:
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

            case RecordMode.Replay:
            {
                var snapshot = await HttpMessageSnapshot
                    .FromRequestAsync(request, _options, cancellationToken)
                    .ConfigureAwait(false);

                var cassette = await GetCassetteAsync(cancellationToken).ConfigureAwait(false);

                RecordedInteraction? found;
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    // Cassette.Find mutates consumption state, so it must not run concurrently.
                    found = cassette.Find(snapshot, _matcher);
                }
                finally
                {
                    _gate.Release();
                }

                if (found is null)
                {
                    throw new CassetteMissException(snapshot, _cassetteName, cassette.Interactions);
                }

                return HttpMessageSnapshot.ToResponseMessage(found.Response, request);
            }

            case RecordMode.Once:
            {
                var snapshot = await HttpMessageSnapshot
                    .FromRequestAsync(request, _options, cancellationToken)
                    .ConfigureAwait(false);

                var cassette = await GetCassetteAsync(cancellationToken).ConfigureAwait(false);

                RecordedInteraction? found;
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    found = cassette.Find(snapshot, _matcher);
                }
                finally
                {
                    _gate.Release();
                }

                if (found is not null)
                {
                    return HttpMessageSnapshot.ToResponseMessage(found.Response, request);
                }

                return await RecordAsync(request, snapshot, cassette, cancellationToken).ConfigureAwait(false);
            }

            case RecordMode.Record:
            {
                var snapshot = await HttpMessageSnapshot
                    .FromRequestAsync(request, _options, cancellationToken)
                    .ConfigureAwait(false);

                var cassette = await GetFreshCassetteAsync(cancellationToken).ConfigureAwait(false);

                return await RecordAsync(request, snapshot, cassette, cancellationToken).ConfigureAwait(false);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(_options.Mode), _options.Mode, "Unknown record mode.");
        }
    }

    private async Task<HttpResponseMessage> RecordAsync(
        HttpRequestMessage request,
        RecordedRequest snapshot,
        ICassette cassette,
        CancellationToken cancellationToken)
    {
        // The network call runs outside the gate so concurrent sends are not serialized on I/O.
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            var recorded = await HttpMessageSnapshot
                .FromResponseAsync(response, _options, cancellationToken)
                .ConfigureAwait(false);

            // Not cancelable: the lock covers only List.Add, and a received response must always be recorded.
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                cassette.Add(new RecordedInteraction(snapshot, recorded, DateTimeOffset.UtcNow));
            }
            finally
            {
                _gate.Release();
            }
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    /// <summary>
    /// Returns the cassette for <see cref="RecordMode.Record"/>. On the first call it is replaced with an empty
    /// cassette, so previously loaded interactions are discarded and the cassette is overwritten on flush.
    /// </summary>
    private async Task<ICassette> GetFreshCassetteAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_recordReset)
            {
                _cassette = new Cassette(_cassetteName);
                _recordReset = true;
            }

            return _cassette!;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ICassette> GetCassetteAsync(CancellationToken cancellationToken)
    {
        if (_cassette is not null)
        {
            return _cassette;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cassette ??= ApplyConsumption(await _store.LoadAsync(_cassetteName, cancellationToken).ConfigureAwait(false));
            return _cassette;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Applies <see cref="RecorderOptions.ConsumeInteractions"/> to a loaded cassette. Stores create cassettes
    /// without knowing the options, so a <see cref="Cassette"/> is rebuilt here with consumption enabled.
    /// </summary>
    private ICassette ApplyConsumption(ICassette loaded)
    {
        if (!_options.ConsumeInteractions || loaded is not Cassette cassette)
        {
            return loaded;
        }

        return new Cassette(cassette.Name, cassette.Interactions, consumeInteractions: true);
    }

    /// <summary>
    /// Saves the cassette to the store if it has unsaved interactions. Does nothing when no cassette has been
    /// loaded yet, when <see cref="RecorderOptions.Mode"/> is <see cref="RecordMode.Passthrough"/> or
    /// <see cref="RecordMode.Replay"/>, or when the cassette is not dirty.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ObjectDisposedException">The handler has been disposed.</exception>
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_cassette is null || !PersistsCassette)
        {
            return;
        }

        // Held across save and MarkClean so an interaction added mid-save is not cleared as clean without being written.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cassette is Cassette dirtyCheck && !dirtyCheck.IsDirty)
            {
                return;
            }

            await _store.SaveAsync(_cassette, cancellationToken).ConfigureAwait(false);

            if (_cassette is Cassette saved)
            {
                saved.MarkClean();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Flushes unsaved interactions to the store, then releases the handler and the inner handler.
    /// </summary>
    /// <remarks>
    /// Exceptions from the flush propagate, so save failures are visible to the caller. The handler is released
    /// even when the flush fails, which discards the unsaved interactions. Calling this again, or calling
    /// <see cref="IDisposable.Dispose"/> afterwards, has no further effect.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            // The flush has already run (or failed), so Dispose(true) must not flush again.
            _skipDisposeFlush = true;
            Dispose(true);
        }
    }

    /// <summary>
    /// Releases the handler. When disposing, flushes unsaved interactions on a thread-pool thread, then disposes
    /// the internal gate and the inner handler.
    /// </summary>
    /// <remarks>
    /// This is a best-effort flush: any exception from the store is swallowed and the interactions that fail to
    /// save are lost silently. Use <see cref="DisposeAsync"/> to observe save failures. Calling Dispose more than
    /// once, or after <see cref="DisposeAsync"/>, has no further effect.
    /// </remarks>
    /// <param name="disposing"><c>true</c> when called from <see cref="IDisposable.Dispose"/>; <c>false</c> from a finalizer.</param>
    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (disposing)
            {
                try
                {
                    if (!_skipDisposeFlush)
                    {
                        // Task.Run keeps the flush off the caller's synchronization context, so blocking here
                        // cannot deadlock on a continuation that needs that context.
                        Task.Run(() => FlushAsync()).GetAwaiter().GetResult();
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // Best-effort flush on dispose: the store failed and the cassette stays unsaved.
                }
                finally
                {
                    _gate.Dispose();
                }
            }
        }
        finally
        {
            // Set after the flush, because FlushAsync rejects calls on a disposed handler.
            _disposed = true;
            base.Dispose(disposing);
        }
    }
}
