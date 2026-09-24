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

    /// <summary>
    /// Creates a handler backed by the default file-system cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options. Defaults are used when <c>null</c>.</param>
    public RecordingHandler(string cassetteName, RecorderOptions? options = null)
        : this(cassetteName, options ?? new RecorderOptions(), store: null!)
    {
    }

    /// <summary>
    /// Creates a handler with an explicit cassette store.
    /// </summary>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="options">Recorder options.</param>
    /// <param name="store">Cassette persistence backend.</param>
    public RecordingHandler(string cassetteName, RecorderOptions options, ICassetteStore store)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cassetteName);
        _cassetteName = cassetteName;
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _store = store;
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
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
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
