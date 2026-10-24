using System.Text.Json;

namespace HttpClientRecorder;

/// <summary>
/// <see cref="ICassetteStore"/> that persists each cassette as <c>{name}.json</c> in a directory.
/// Saves are atomic: data is written to a temporary file which then replaces the target.
/// </summary>
public sealed class FileCassetteStore : ICassetteStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>
    /// Creates a store that keeps cassettes in <paramref name="directory"/>. The directory is created on first save.
    /// </summary>
    /// <param name="directory">Directory that holds the cassette files. Relative paths are resolved to full paths.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is <c>null</c>, empty or whitespace.</exception>
    public FileCassetteStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        Directory = Path.GetFullPath(directory);
    }

    /// <summary>
    /// Full path of the directory that holds the cassette files.
    /// </summary>
    public string Directory { get; }

    /// <inheritdoc />
    public async Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var path = GetPath(name);
        if (!File.Exists(path))
        {
            return new Cassette(name);
        }

        await using var stream = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<CassetteFile>(stream, SerializerOptions, cancellationToken)
            ?? throw new InvalidDataException($"Cassette file '{path}' is empty.");

        return new Cassette(name, file.Interactions);
    }

    /// <inheritdoc />
    public async Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cassette);
        ArgumentException.ThrowIfNullOrWhiteSpace(cassette.Name);

        System.IO.Directory.CreateDirectory(Directory);

        var fileName = CassetteNameSanitizer.ToFileName(cassette.Name);
        var target = GetPath(cassette.Name);
        var temp = Path.Combine(Directory, $"{fileName}.{Guid.NewGuid():N}.tmp");

        var file = new CassetteFile
        {
            Version = 1,
            Name = cassette.Name,
            Interactions = cassette.Interactions.ToList(),
        };

        try
        {
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, file, SerializerOptions, cancellationToken);
            }

            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <remarks>
    /// Names are sanitized by <see cref="CassetteNameSanitizer"/>, so separators and <c>..</c> never leave <see cref="Directory"/>.
    /// </remarks>
    private string GetPath(string name)
    {
        return Path.Combine(Directory, CassetteNameSanitizer.ToFileName(name) + ".json");
    }

    /// <summary>
    /// On-disk representation of a cassette.
    /// </summary>
    private sealed class CassetteFile
    {
        public int Version { get; set; }

        public string Name { get; set; } = string.Empty;

        public List<RecordedInteraction> Interactions { get; set; } = new();
    }
}
