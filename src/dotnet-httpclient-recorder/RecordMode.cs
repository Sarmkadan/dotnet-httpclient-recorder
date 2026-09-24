namespace HttpClientRecorder;

/// <summary>
/// Controls how the recorder behaves when a request is intercepted.
/// </summary>
public enum RecordMode
{
    /// <summary>
    /// Replay from cassette if a match exists, otherwise perform the real request and record it.
    /// </summary>
    Once,

    /// <summary>
    /// Always perform the real request and overwrite the cassette.
    /// </summary>
    Record,

    /// <summary>
    /// Only replay from cassette. Unmatched requests throw <see cref="CassetteMissException"/>.
    /// </summary>
    Replay,

    /// <summary>
    /// Bypass the cassette entirely and pass requests through to the network.
    /// </summary>
    Passthrough,
}
