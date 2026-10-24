namespace HttpClientRecorder;

/// <summary>
/// How headers listed for redaction are treated before they are recorded.
/// </summary>
public enum RedactionStyle
{
    /// <summary>
    /// Redacted headers are dropped from the recording entirely.
    /// </summary>
    Remove,

    /// <summary>
    /// Redacted headers are kept, but their value is replaced with <c>[REDACTED]</c>.
    /// </summary>
    Mask,
}
