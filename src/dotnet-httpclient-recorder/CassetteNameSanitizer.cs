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

    /// <summary>
    /// Converts <paramref name="name"/> into a file name without an extension.
    /// </summary>
    /// <remarks>
    /// The name is trimmed. Every character in <see cref="Path.GetInvalidFileNameChars"/> and every space becomes <c>_</c>,
    /// and runs of <c>_</c> collapse into one. A result longer than 150 characters is truncated and suffixed with <c>_</c>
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
        var invalidChars = Path.GetInvalidFileNameChars();

        var builder = new StringBuilder(trimmed.Length);
        foreach (var c in trimmed)
        {
            var replacement = c == ' ' || Array.IndexOf(invalidChars, c) >= 0 ? '_' : c;
            if (replacement == '_' && builder.Length > 0 && builder[^1] == '_')
            {
                continue;
            }

            builder.Append(replacement);
        }

        var sanitized = builder.ToString();
        if (sanitized.Length <= MaxBaseLength)
        {
            return sanitized;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(trimmed));
        var hashHex = Convert.ToHexString(hash, 0, HashHexLength / 2).ToLowerInvariant();

        return $"{sanitized[..MaxBaseLength]}_{hashHex}";
    }
}
