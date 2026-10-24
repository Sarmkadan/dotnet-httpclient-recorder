using System.Collections.Concurrent;

namespace HttpClientRecorder;

/// <summary>
/// <see cref="ICassetteStore"/> that keeps cassettes in process memory. Intended for unit tests that need
/// to exercise recording and replay without touching the file system.
/// </summary>
/// <remarks>
/// Each save replaces the stored list with a fresh copy, and stored lists are never mutated afterwards.
/// Readers therefore always see a complete snapshot without additional locking.
/// </remarks>
public sealed class InMemoryCassetteStore : ICassetteStore
{
    private readonly ConcurrentDictionary<string, List<RecordedInteraction>> _cassettes = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();

        if (!_cassettes.TryGetValue(name, out var stored))
        {
            return Task.FromResult<ICassette>(new Cassette(name));
        }

        return Task.FromResult<ICassette>(new Cassette(name, stored));
    }

    /// <inheritdoc />
    public Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cassette);
        cancellationToken.ThrowIfCancellationRequested();

        _cassettes[cassette.Name] = new List<RecordedInteraction>(cassette.Interactions);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns <c>true</c> if a cassette with the given name has been saved to this store.
    /// </summary>
    /// <param name="name">Cassette name.</param>
    /// <returns><c>true</c> if the cassette exists; otherwise <c>false</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c>, empty or whitespace.</exception>
    public bool Contains(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return _cassettes.ContainsKey(name);
    }

    /// <summary>
    /// Returns the interactions currently stored under the given cassette name. Intended for assertions in tests.
    /// </summary>
    /// <param name="name">Cassette name.</param>
    /// <returns>A read-only view of the stored interactions.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c>, empty or whitespace.</exception>
    /// <exception cref="KeyNotFoundException">No cassette with the given name has been saved to this store.</exception>
    public IReadOnlyList<RecordedInteraction> Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_cassettes.TryGetValue(name, out var stored))
        {
            throw new KeyNotFoundException($"No cassette named '{name}' has been saved to this store.");
        }

        return stored.AsReadOnly();
    }
}
