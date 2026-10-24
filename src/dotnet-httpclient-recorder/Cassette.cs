namespace HttpClientRecorder;

/// <summary>
/// In-memory <see cref="ICassette"/> that keeps interactions in the order they were recorded or loaded.
/// </summary>
public sealed class Cassette : ICassette
{
    private readonly List<RecordedInteraction> _interactions;
    private readonly HashSet<int> _consumed = new();
    private readonly bool _consumeInteractions;

    /// <summary>
    /// Creates a new cassette.
    /// </summary>
    /// <param name="name">Logical name of the cassette.</param>
    /// <param name="interactions">Initial interactions, or <c>null</c> to start empty.</param>
    /// <param name="consumeInteractions">
    /// When <c>true</c>, an interaction returned by <see cref="Find"/> is not returned again.
    /// </param>
    public Cassette(string name, IEnumerable<RecordedInteraction>? interactions = null, bool consumeInteractions = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name;
        _interactions = interactions is null
            ? new List<RecordedInteraction>()
            : new List<RecordedInteraction>(interactions);
        _consumeInteractions = consumeInteractions;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public IReadOnlyList<RecordedInteraction> Interactions => _interactions;

    /// <summary>
    /// <c>true</c> if the cassette has been modified since it was loaded or last marked clean.
    /// </summary>
    public bool IsDirty { get; private set; }

    /// <inheritdoc />
    public void Add(RecordedInteraction interaction)
    {
        ArgumentNullException.ThrowIfNull(interaction);

        _interactions.Add(interaction);
        IsDirty = true;
    }

    /// <summary>
    /// Clears the dirty flag. Called by <c>RecordingHandler.FlushAsync</c> after a successful save.
    /// </summary>
    public void MarkClean()
    {
        IsDirty = false;
    }

    /// <inheritdoc />
    public RecordedInteraction? Find(RecordedRequest request, IRequestMatcher matcher)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(matcher);

        for (var i = 0; i < _interactions.Count; i++)
        {
            if (_consumed.Contains(i))
            {
                continue;
            }

            var interaction = _interactions[i];
            if (!matcher.Matches(request, interaction.Request))
            {
                continue;
            }

            if (_consumeInteractions)
            {
                _consumed.Add(i);
            }

            return interaction;
        }

        return null;
    }
}
