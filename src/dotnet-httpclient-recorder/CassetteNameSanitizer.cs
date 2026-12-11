using System.Security.Cryptography;
using System.Text;

namespace HttpClientRecorder;

/// <summary>
/// Converts logical cassette names, such as test names, into file names that are safe on the current platform.
/// </summary>
public static class CassetteNameSanitizer
{
    private const int MaxBaseLength = 150;
    private const int HashHexLength = 8;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// Converts <paramref name="name"/> into a file name without an extension.
    /// </summary>
    /// <remarks>
    /// The result depends only on the name, never on the operating system, so a cassette recorded on one OS is found on
    /// every other. The name is trimmed. Control characters (0-31), <c>"</c>, <c>*</c>, <c>/</c>, <c>:</c>, <c>&lt;</c>,
    /// <c>&gt;</c>, <c>?</c>, <c>\</c>, <c>|</c> and spaces become <c>_</c>, and runs of <c>_</c> collapse into one.
    /// Trailing <c>.</c> and <c>_</c> are removed; if nothing remains the result is <c>_</c>. If the text before the first
    /// <c>.</c> is a Windows device name (CON, PRN, AUX, NUL, COM1-COM9, LPT1-LPT9, case-insensitive), <c>_</c> is inserted
    /// after it. A result longer than 150 characters is truncated (never inside a surrogate pair) and suffixed with <c>_</c>
    /// and the first 8 hex characters of the SHA-256 of the trimmed name, so distinct long names stay distinct.
    /// </remarks>
    /// <param name="name">The logical cassette name.</param>
    /// <returns>A file name that can be used as <c>{result}.json</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c>, empty or whitespace.</exception>
    public static string ToFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Cassette name must not be null, empty or whitespace.", nameof(name));
        }

        var trimmed = name.Trim();

        var builder = new StringBuilder(trimmed.Length);
        foreach (var c in trimmed)
        {
            var replacement = c == ' ' || IsInvalidChar(c) ? '_' : c;
            if (replacement == '_' && builder.Length > 0 && builder[^1] == '_')
            {
                continue;
            }

            builder.Append(replacement);
        }

        var sanitized = builder.ToString().TrimEnd('.', '_');
        if (sanitized.Length == 0)
        {
            return "_";
        }

        var dotIndex = sanitized.IndexOf('.');
        var stemLength = dotIndex < 0 ? sanitized.Length : dotIndex;
        if (ReservedDeviceNames.Contains(sanitized[..stemLength]))
        {
            sanitized = $"{sanitized[..stemLength]}_{sanitized[stemLength..]}";
        }

        if (sanitized.Length <= MaxBaseLength)
        {
            return sanitized;
        }

        var cutLength = MaxBaseLength;
        if (char.IsHighSurrogate(sanitized[cutLength - 1]))
        {
            cutLength--;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(trimmed));
        var hashHex = Convert.ToHexString(hash, 0, HashHexLength / 2).ToLowerInvariant();

        return $"{sanitized[..cutLength]}_{hashHex}";
    }

    private static bool IsInvalidChar(char c)
    {
        return c < ' ' || c is '"' or '*' or '/' or ':' or '<' or '>' or '?' or '\\' or '|';
    }
}
