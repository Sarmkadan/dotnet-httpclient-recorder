namespace HttpClientRecorder;

/// <summary>
/// Filters header collections before they are recorded, so secrets never reach a cassette.
/// </summary>
public static class HeaderRedactor
{
    private const string MaskValue = "[REDACTED]";

    /// <summary>
    /// Produces a case-insensitive header dictionary with the headers in <paramref name="redactedNames"/> removed or masked.
    /// </summary>
    /// <remarks>
    /// Headers that share a name, such as those coming from both <c>HttpRequestMessage.Headers</c> and <c>Content.Headers</c>,
    /// have their values concatenated in order. With <see cref="RedactionStyle.Mask"/> a redacted header keeps a single value <c>[REDACTED]</c>.
    /// </remarks>
    /// <param name="headers">The headers to filter, in order.</param>
    /// <param name="redactedNames">Header names to redact. Matching uses <c>redactedNames.Contains(name)</c>.</param>
    /// <param name="style">Whether redacted headers are removed or masked. Default: <see cref="RedactionStyle.Remove"/>.</param>
    /// <returns>A read-only view of the remaining headers, keyed case-insensitively.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="headers"/> or <paramref name="redactedNames"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a defined <see cref="RedactionStyle"/> value.</exception>
    public static IReadOnlyDictionary<string, string[]> Redact(
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers,
        ISet<string> redactedNames,
        RedactionStyle style = RedactionStyle.Remove)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(redactedNames);
        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style, "Unknown redaction style.");
        }

        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, values) in headers)
        {
            if (redactedNames.Contains(name))
            {
                if (style == RedactionStyle.Mask)
                {
                    result[name] = [MaskValue];
                }

                continue;
            }

            result[name] = result.TryGetValue(name, out var existing)
                ? [.. existing, .. values]
                : [.. values];
        }

        return result;
    }
}
