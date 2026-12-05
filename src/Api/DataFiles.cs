using System.Text.Json;
using System.Text.Json.Serialization;

namespace TokyoWS.Api;

internal sealed class StorageUnavailableException : Exception;

internal sealed class DataFiles(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string root = configuration["Data:Directory"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TokyoWS");

    private readonly Lock sync = new();

    public T Access<T>(Func<T> action)
    {
        lock (sync)
        {
            try
            {
                Directory.CreateDirectory(root);
                using var lease = new FileStream(Path.Combine(root, ".workbench.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
                return action();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                throw new StorageUnavailableException();
            }
        }
    }

    public T? Read<T>(string area, string key)
    {
        var file = FilePath(area, key);
        if (!File.Exists(file))
        {
            return default;
        }

        using var input = File.OpenRead(file);
        return JsonSerializer.Deserialize<T>(input, Json) ?? throw new StorageUnavailableException();
    }

    public IReadOnlyList<T> List<T>(string area, int limit)
    {
        var directory = Path.Combine(root, area);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return new DirectoryInfo(directory).EnumerateFiles("*.json")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.Name, StringComparer.Ordinal)
            .Take(limit)
            .Select(file => Read<T>(area, Path.GetFileNameWithoutExtension(file.Name))
                ?? throw new StorageUnavailableException())
            .ToArray();
    }

    public void Save<T>(string area, string key, T item)
    {
        var directory = Path.Combine(root, area);
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, item, Json);
                output.Flush(flushToDisk: true);
            }

            File.Move(temporary, FilePath(area, key), overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private string FilePath(string area, string key) => Path.Combine(root, area, key + ".json");
}
