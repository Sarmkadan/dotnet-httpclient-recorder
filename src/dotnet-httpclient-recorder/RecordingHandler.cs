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
public sealed class RecordingHandler : DelegatingHandler
{
    private readonly string _cassetteName;
    private readonly RecorderOptions _options;
    private readonly ICassetteStore _store;
    private readonly IRequestMatcher _matcher;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ICassette? _cassette;

    /// <summary>
    /// Creates a handler backed by the default file-system cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options. Defaults are used when <c>null</c>.</param>
    public RecordingHandler(string cassetteName, RecorderOptions? options = null)
        : this(cassetteName, options ?? new RecorderOptions(), store: null)
    {
    }

    /// <summary>
    /// Creates a handler with an explicit cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options.</param>
    /// <param name="store">Cassette persistence backend. Defaults to a <see cref="FileCassetteStore"/> in <see cref="RecorderOptions.CassetteDirectory"/> when <c>null</c>.</param>
    public RecordingHandler(string cassetteName, RecorderOptions options, ICassetteStore? store)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cassetteName);
        _cassetteName = cassetteName;
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _store = store ?? new FileCassetteStore(_options.CassetteDirectory);
        _matcher = _options.Matcher ?? new DefaultRequestMatcher(_options);
    }

    /// <summary>
    /// The cassette name this handler operates on.
    /// </summary>
    public string CassetteName => _cassetteName;

    /// <summary>
    /// The active options.
    /// </summary>
    public RecorderOptions Options => _options;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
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
                    throw new CassetteMissException(snapshot);
                }

                return HttpMessageSnapshot.ToResponseMessage(found.Response, request);
            }

            case RecordMode.Once:
            case RecordMode.Record:
                throw new NotImplementedException();

            default:
                throw new ArgumentOutOfRangeException(nameof(_options.Mode), _options.Mode, "Unknown record mode.");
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
            _cassette ??= await _store.LoadAsync(_cassetteName, cancellationToken).ConfigureAwait(false);
            return _cassette;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Flushes any newly recorded interactions to the cassette store.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task FlushAsync(CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
    }
}
