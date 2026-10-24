namespace HttpClientRecorder;

/// <summary>
/// Configuration for <see cref="RecordingHandler"/>.
/// </summary>
public sealed class RecorderOptions
{
    /// <summary>
    /// Record/replay behavior. Default: <see cref="RecordMode.Once"/>.
    /// </summary>
    public RecordMode Mode { get; set; } = RecordMode.Once;

    /// <summary>
    /// Directory where cassette files are stored. Default: <c>./cassettes</c> relative to the working directory.
    /// </summary>
    public string CassetteDirectory { get; set; } = "cassettes";

    /// <summary>
    /// Request headers that are stripped before recording (e.g. <c>Authorization</c>).
    /// Matching is case-insensitive.
    /// </summary>
    public ISet<string> RedactedRequestHeaders { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Authorization", "Cookie" };

    /// <summary>
    /// Response headers that are stripped before recording (e.g. <c>Set-Cookie</c>).
    /// Matching is case-insensitive.
    /// </summary>
    public ISet<string> RedactedResponseHeaders { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Set-Cookie" };

    /// <summary>
    /// How headers listed in <see cref="RedactedRequestHeaders"/> and <see cref="RedactedResponseHeaders"/> are recorded.
    /// <see cref="RedactionStyle.Remove"/> drops them; <see cref="RedactionStyle.Mask"/> keeps them with the value <c>[REDACTED]</c>.
    /// Default: <see cref="RedactionStyle.Remove"/>.
    /// </summary>
    public RedactionStyle RedactionStyle { get; set; } = RedactionStyle.Remove;

    /// <summary>
    /// Headers that take part in request matching. Empty means headers are ignored when matching.
    /// </summary>
    public ISet<string> MatchOnHeaders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the request body participates in matching. Default: <c>true</c>.
    /// </summary>
    public bool MatchOnBody { get; set; } = true;

    /// <summary>
    /// Whether each recorded interaction may be replayed only once per cassette load. Default: <c>false</c>.
    /// </summary>
    public bool ConsumeInteractions { get; set; }

    /// <summary>
    /// Custom matcher. When <c>null</c>, a default matcher built from the options above is used.
    /// </summary>
    public IRequestMatcher? Matcher { get; set; }
}
