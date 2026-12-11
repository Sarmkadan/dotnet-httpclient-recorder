using System.Collections.Concurrent;

namespace HttpClientRecorder.DependencyInjection;

/// <summary>
/// Holds one <see cref="RecordingHandler"/> per cassette name for the <see cref="RecorderHttpClientBuilderExtensions.AddHttpRecorder"/> pipelines of a
/// service provider. Every pipeline that uses the same cassette shares its loaded interactions and its unsaved state,
/// so <see cref="FlushAllAsync"/> saves everything that was recorded through DI.
/// </summary>
/// <remarks>
/// Register it as a singleton; <see cref="RecorderHttpClientBuilderExtensions.AddHttpRecorder"/> registers it with <c>TryAddSingleton</c> when it is absent.
/// Disposing the registry (for example by disposing the service provider) saves all cassettes. The primary handler
/// configured on the named client is bypassed when recording through DI: requests go to the handler this registry
/// creates for each cassette.
/// </remarks>
public sealed class HttpRecorderRegistry : IAsyncDisposable, IDisposable
{
    private readonly ConcurrentDictionary<string, Lazy<RecordingHandler>> _recorders = new(StringComparer.Ordinal);
    private readonly Func<HttpMessageHandler> _primaryHandlerFactory;
    private bool _disposed;

    /// <summary>
    /// Creates a registry.
    /// </summary>
    /// <param name="primaryHandlerFactory">
    /// Creates the innermost handler for each cassette's recorder. Called once per cassette name. The registry disposes
    /// it. When <c>null</c>, a new <see cref="HttpClientHandler"/> is created.
    /// </param>
    public HttpRecorderRegistry(Func<HttpMessageHandler>? primaryHandlerFactory = null)
    {
        _primaryHandlerFactory = primaryHandlerFactory ?? (() => new HttpClientHandler());
    }

    /// <summary>
    /// Saves every cassette that has unsaved interactions. All cassettes are attempted even when one fails.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="AggregateException">One or more cassettes could not be saved. <see cref="AggregateException.InnerExceptions"/> lists each failure.</exception>
    /// <exception cref="ObjectDisposedException">The registry has been disposed.</exception>
    public async Task FlushAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await FlushRecordersAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a pipeline handler that forwards to the shared recorder for <paramref name="cassetteName"/>.
    /// </summary>
    /// <remarks>
    /// The recorder is created by the first call for a cassette name. Later calls with the same name reuse it and
    /// ignore their <paramref name="options"/> and <paramref name="store"/>.
    /// </remarks>
    internal DelegatingHandler CreatePipelineHandler(string cassetteName, RecorderOptions options, ICassetteStore store)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var recorder = _recorders.GetOrAdd(
            cassetteName,
            _ => new Lazy<RecordingHandler>(
                () => new RecordingHandler(cassetteName, options, store)
                {
                    InnerHandler = _primaryHandlerFactory(),
                },
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        return new RecorderPipelineHandler(recorder);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Saves all cassettes, then releases the recorders. A save failure is thrown from this method, and the
    /// recorders are still released.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            await FlushRecordersAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            foreach (var recorder in _recorders.Values)
            {
                // A save failure was already thrown above. A second attempt inside the recorder's own dispose would
                // fail the same way and hide the remaining recorders, so its exception is ignored here.
                try
                {
                    await recorder.Value.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // Already reported by FlushRecordersAsync, or the inner handler failed to dispose.
                }
            }
        }
    }

    /// <summary>
    /// Synchronous counterpart of <see cref="DisposeAsync"/>. Blocks the calling thread until the cassettes are saved.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Task.Run keeps the save off the caller's synchronization context, so blocking here cannot deadlock.
        Task.Run(async () => await DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
    }

    private async Task FlushRecordersAsync(CancellationToken cancellationToken)
    {
        var failures = new List<Exception>();

        foreach (var recorder in _recorders.Values)
        {
            try
            {
                await recorder.Value.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add(ex);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("One or more cassettes could not be saved.", failures);
        }
    }

    /// <summary>
    /// Per-pipeline handler. It owns only its invoker, so disposing the pipeline never disposes the shared recorder.
    /// </summary>
    private sealed class RecorderPipelineHandler : DelegatingHandler
    {
        private readonly HttpMessageInvoker _invoker;

        public RecorderPipelineHandler(RecordingHandler recorder)
        {
            _invoker = new HttpMessageInvoker(recorder, disposeHandler: false);
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            _invoker.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _invoker.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
