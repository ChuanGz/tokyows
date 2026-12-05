using System.Data;
using Microsoft.Data.Sqlite;

namespace TokyoWS.Engine.Infra;

public interface ISchema
{
    string ModuleName { get; }

    string Sql { get; }
}

public sealed class DbSession : IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly SqliteTransaction transaction;
    private bool committed;

    internal DbSession(SqliteConnection connection, SqliteTransaction transaction)
    {
        this.connection = connection;
        this.transaction = transaction;
    }

    internal List<Action> AfterCommit { get; } = [];

    public async Task<int> ExecuteAsync(string sql, object? parameters = null)
    {
        await using var command = Create(sql, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<T?> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var command = Create(sql, parameters);
        var value = await command.ExecuteScalarAsync();
        if (value is null or DBNull)
        {
            return default;
        }

        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, Func<SqliteDataReader, T> map, object? parameters = null)
    {
        await using var command = Create(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    public async Task<T?> SingleAsync<T>(string sql, Func<SqliteDataReader, T> map, object? parameters = null)
        where T : class
    {
        var rows = await QueryAsync(sql, map, parameters);
        return rows.Count == 0 ? null : rows[0];
    }

    public async Task CommitAsync()
    {
        await transaction.CommitAsync();
        committed = true;
        foreach (var action in AfterCommit)
        {
            action();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!committed)
        {
            await transaction.RollbackAsync();
        }

        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }

    private SqliteCommand Create(string sql, object? parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        if (parameters is not null)
        {
            foreach (var property in parameters.GetType().GetProperties())
            {
                var value = property.GetValue(parameters);
                command.Parameters.AddWithValue("@" + property.Name, ToDb(value));
            }
        }

        return command;
    }

    private static object ToDb(object? value) => value switch
    {
        null => DBNull.Value,
        bool flag => flag ? 1 : 0,
        DateTimeOffset time => time.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        Enum enumeration => enumeration.ToString(),
        _ => value,
    };
}

public sealed class Database(string path) : IDisposable
{
    public string Path { get; } = path;

    public void Dispose()
    {
        using var connection = new SqliteConnection(ConnectionString);
        SqliteConnection.ClearPool(connection);
    }

    private string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = Path,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Private,
        DefaultTimeout = 30,
        Pooling = true,
    }.ToString();

    public Task<DbSession> BeginAsync(CancellationToken cancellationToken = default) => OpenAsync(deferred: false, cancellationToken);

    public Task<DbSession> ReadAsync(CancellationToken cancellationToken = default) => OpenAsync(deferred: true, cancellationToken);

    private async Task<DbSession> OpenAsync(bool deferred, CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 30000;";
            await pragma.ExecuteNonQueryAsync(cancellationToken);
        }

        var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred);
        return new DbSession(connection, transaction);
    }

    public async Task MigrateAsync(IEnumerable<ISchema> schemas, CancellationToken cancellationToken = default)
    {
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        await using (var connection = new SqliteConnection(ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var wal = connection.CreateCommand();
            wal.CommandText = "PRAGMA journal_mode = WAL;";
            await wal.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var session = await BeginAsync(cancellationToken);
        foreach (var schema in schemas)
        {
            await session.ExecuteAsync(schema.Sql);
        }

        await session.CommitAsync();
    }
}

public static class ReaderExtensions
{
    public static string? Text(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    public static string Required(this SqliteDataReader reader, string column) => reader.Text(column) ?? string.Empty;

    public static long Number(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? 0 : reader.GetInt64(ordinal);
    }

    public static long? NullableLong(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
    }

    public static decimal? NullableDecimal(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : Convert.ToDecimal(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool Bool(this SqliteDataReader reader, string column) => reader.Number(column) != 0;

    public static bool? NullableBool(this SqliteDataReader reader, string column) => reader.NullableLong(column) is { } value ? value != 0 : null;

    public static DateTimeOffset Time(this SqliteDataReader reader, string column) =>
        DateTimeOffset.Parse(reader.Required(column), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);

    public static DateTimeOffset? NullableTime(this SqliteDataReader reader, string column) =>
        reader.Text(column) is { } text ? DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind) : null;

    public static TEnum Enum<TEnum>(this SqliteDataReader reader, string column)
        where TEnum : struct, Enum => System.Enum.Parse<TEnum>(reader.Required(column));
}
