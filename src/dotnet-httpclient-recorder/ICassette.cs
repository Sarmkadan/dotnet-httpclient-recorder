namespace HttpClientRecorder;

/// <summary>
/// An ordered collection of recorded HTTP interactions that can be persisted and reloaded.
/// </summary>
public interface ICassette
{
    /// <summary>
    /// Logical name of the cassette (usually derived from the test name).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// All interactions currently held in the cassette.
    /// </summary>
    IReadOnlyList<RecordedInteraction> Interactions { get; }

    /// <summary>
    /// Appends a new interaction to the cassette.
    /// </summary>
    /// <param name="interaction">The interaction to add.</param>
    void Add(RecordedInteraction interaction);

    /// <summary>
    /// Finds the first unconsumed interaction matching <paramref name="request"/> using <paramref name="matcher"/>.
    /// </summary>
    /// <param name="request">The live request to match against.</param>
    /// <param name="matcher">The matching strategy.</param>
    /// <returns>The matching interaction, or <c>null</c> if none.</returns>
    RecordedInteraction? Find(RecordedRequest request, IRequestMatcher matcher);
}

/// <summary>
/// Persists cassettes to and from a backing store (file system, in-memory, ...).
/// </summary>
public interface ICassetteStore
{
    /// <summary>
    /// Loads a cassette by name, returning an empty cassette if none exists.
    /// </summary>
    /// <param name="name">Cassette name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a cassette, overwriting any existing one with the same name.
    /// </summary>
    /// <param name="cassette">The cassette to save.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default);
}
