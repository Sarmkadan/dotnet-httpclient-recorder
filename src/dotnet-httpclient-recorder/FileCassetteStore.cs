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
        CassetteFile? file;
        try
        {
            file = await JsonSerializer.DeserializeAsync<CassetteFile>(stream, SerializerOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Cassette file '{path}' is not valid JSON: {ex.Message}", ex);
        }

        if (file is null)
        {
            throw new InvalidDataException($"Cassette file '{path}' is empty.");
        }

        if (file.Version < 1)
        {
            throw new InvalidDataException($"Cassette file '{path}' has no valid format version (found {file.Version}); expected version 1.");
        }

        if (file.Version > 1)
        {
            throw new InvalidDataException($"Cassette file '{path}' has format version {file.Version}, but this build reads only version 1; upgrade HttpClientRecorder to load it.");
        }

        if (!string.IsNullOrEmpty(file.Name) && !string.Equals(file.Name, name, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Cassette file '{path}' stores cassette '{file.Name}', not '{name}'. Both names map to the same file; rename one of the cassettes.");
        }

        if (file.Interactions is null)
        {
            throw new InvalidDataException($"Cassette file '{path}' has a null interactions list; expected an array.");
        }

        var interactions = new List<RecordedInteraction>(file.Interactions.Count);
        for (var i = 0; i < file.Interactions.Count; i++)
        {
            var interaction = file.Interactions[i];
            if (interaction?.Request?.Headers is null || interaction.Response?.Headers is null)
            {
                throw new InvalidDataException($"Cassette file '{path}' has a null or incomplete interaction at index {i}.");
            }

            interactions.Add(interaction with
            {
                Request = interaction.Request with { Headers = CopyHeaders(interaction.Request.Headers) },
                Response = interaction.Response with { Headers = CopyHeaders(interaction.Response.Headers) },
            });
        }

        return new Cassette(name, interactions);
    }

    /// <summary>
    /// Copies headers into a case-insensitive dictionary, matching the comparer used when headers are recorded live.
    /// </summary>
    private static Dictionary<string, string[]> CopyHeaders(IReadOnlyDictionary<string, string[]> headers)
    {
        return new Dictionary<string, string[]>(headers, StringComparer.OrdinalIgnoreCase);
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
