namespace HttpClientRecorder;

/// <summary>
/// Checks <see cref="RecorderOptions"/> for combinations that cannot work at runtime.
/// </summary>
public static class RecorderOptionsValidator
{
    /// <summary>
    /// Throws if <paramref name="options"/> has any validation errors.
    /// </summary>
    /// <remarks>
    /// The exception message contains every error from <see cref="GetErrors"/>, one per line.
    /// </remarks>
    /// <param name="options">The options to validate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> has one or more validation errors.</exception>
    public static void Validate(RecorderOptions options)
    {
        var errors = GetErrors(options);
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(Environment.NewLine, errors));
        }
    }

    /// <summary>
    /// Returns a description of each validation error in <paramref name="options"/>. An empty list means the options are valid.
    /// </summary>
    /// <remarks>
    /// Rules:
    /// <list type="bullet">
    /// <item><description><see cref="RecorderOptions.CassetteDirectory"/> must not be empty or whitespace, must not contain invalid path characters, and must not contain control characters (U+0000 to U+001F).</description></item>
    /// <item><description><see cref="RecorderOptions.Mode"/> must be a defined <see cref="RecordMode"/> value.</description></item>
    /// <item><description>A header must not appear in both <see cref="RecorderOptions.MatchOnHeaders"/> and
    /// <see cref="RecorderOptions.RedactedRequestHeaders"/>, because a redacted header can never match.
    /// This rule is skipped when <see cref="RecorderOptions.Matcher"/> is set, since the custom matcher decides matching.</description></item>
    /// <item><description>When <see cref="RecorderOptions.Matcher"/> is set, <see cref="RecorderOptions.MatchOnHeaders"/> must be empty,
    /// because the custom matcher replaces the default one that would use it.</description></item>
    /// </list>
    /// </remarks>
    /// <param name="options">The options to validate.</param>
    /// <returns>The validation errors, or an empty list if the options are valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    public static IReadOnlyList<string> GetErrors(RecorderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        ValidateCassetteDirectory(options.CassetteDirectory, errors);
        ValidateMode(options.Mode, errors);

        if (options.Matcher is null)
        {
            ValidateHeaderConflicts(options, errors);
        }
        else
        {
            ValidateMatcherConflicts(options, errors);
        }

        return errors;
    }

    private static void ValidateCassetteDirectory(string directory, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            errors.Add("CassetteDirectory must not be empty.");
            return;
        }

        // Path.GetInvalidPathChars is platform-specific (on Linux only '\0'), so control characters are rejected explicitly.
        if (directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || directory.Any(c => c < 0x20))
        {
            errors.Add($"CassetteDirectory '{directory}' contains invalid path characters.");
        }
    }

    private static void ValidateMode(RecordMode mode, List<string> errors)
    {
        if (!Enum.IsDefined(mode))
        {
            errors.Add($"Mode '{(int)mode}' is not a defined RecordMode value.");
        }
    }

    private static void ValidateMatcherConflicts(RecorderOptions options, List<string> errors)
    {
        // MatchOnBody is not checked: it defaults to true, so a custom matcher cannot tell whether it was set deliberately.
        if (options.MatchOnHeaders.Count == 0)
        {
            return;
        }

        var names = string.Join(", ", options.MatchOnHeaders.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
        errors.Add($"MatchOnHeaders ({names}) has no effect because a custom Matcher is set; compose DefaultRequestMatcher with CompositeRequestMatcher instead.");
    }

    private static void ValidateHeaderConflicts(RecorderOptions options, List<string> errors)
    {
        // Compared case-insensitively regardless of the comparer the caller used for the sets.
        var redacted = new HashSet<string>(options.RedactedRequestHeaders, StringComparer.OrdinalIgnoreCase);

        var conflicts = options.MatchOnHeaders
            .Where(redacted.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

        foreach (var name in conflicts)
        {
            errors.Add($"Header '{name}' is both matched on and redacted; a redacted header can never match.");
        }
    }
}
