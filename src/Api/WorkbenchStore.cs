using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace TokyoWS.Api;

internal sealed class StorageUnavailableException : Exception;

internal sealed class WorkbenchStore(IConfiguration configuration)
{
    private static readonly string[] Migrations =
    [
        string.Join('\n', RunRows.Schema, TeamRoster.Schema, PoolCatalog.Schema, FlowVersion.Schema, GrowthBoard.Schema),
    ];

    private readonly string root = configuration["Data:Directory"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TokyoWS");

    private readonly Lock sync = new();
    private bool migrated;

    public T Access<T>(Func<StoreSession, T> action)
    {
        lock (sync)
        {
            try
            {
                using var connection = Open();
                using var transaction = connection.BeginTransaction();
                var result = action(new StoreSession(connection, transaction));
                transaction.Commit();
                return result;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException or JsonException)
            {
                throw new StorageUnavailableException();
            }
        }
    }

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(root);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(root, "tokyows.db"),
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        connection.Open();
        if (!migrated)
        {
            Migrate(connection);
            migrated = true;
        }

        return connection;
    }

    private static void Migrate(SqliteConnection connection)
    {
        new StoreSession(connection, null).Execute("PRAGMA journal_mode = WAL");
        using var transaction = connection.BeginTransaction();
        var session = new StoreSession(connection, transaction);
        session.Execute("""
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                applied_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)
            """);
        var applied = session.Query("SELECT COALESCE(MAX(version), 0) FROM schema_migrations", row => row.GetInt32(0))[0];
        foreach (var (script, version) in Migrations.Select((script, index) => (script, index + 1)).Skip(applied))
        {
            session.Execute(script);
            session.Execute("INSERT INTO schema_migrations (version) VALUES ($version)", ("$version", version));
        }

        transaction.Commit();
    }
}

internal sealed class StoreSession(SqliteConnection connection, SqliteTransaction? transaction)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Key(Guid id) => id.ToString("N");

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Json);

    public static T FromJson<T>(string text) => JsonSerializer.Deserialize<T>(text, Json) ?? throw new StorageUnavailableException();

    public int Execute(string sql, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    public IReadOnlyList<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    public T? Find<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] values)
        where T : class
    {
        var rows = Query(sql, map, values);
        return rows.Count == 0 ? null : rows[0];
    }

    private SqliteCommand Command(string sql, (string Name, object? Value)[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}
