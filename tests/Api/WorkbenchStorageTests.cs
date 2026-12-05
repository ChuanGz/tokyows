using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TokyoWS.Tests;

public sealed class WorkbenchStorageTests : IDisposable
{
    private readonly string data = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SavedVersionsKeepEarlierRevisions()
    {
        using (var factory = Start("Team"))
        using (var client = factory.CreateClient())
        {
            using var first = await client.PutAsJsonAsync("/api/team/plan", new { revision = 1, assignment = "backup" });
            using var second = await client.PutAsJsonAsync("/api/team/plan", new { revision = 2, assignment = "primary" });
            first.EnsureSuccessStatusCode();
            second.EnsureSuccessStatusCode();
        }

        using var connection = Open();
        Assert.Equal(1L, Scalar(connection, "SELECT MAX(version) FROM schema_migrations"));
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM team_versions"));
        Assert.Equal("backup", Scalar(connection, "SELECT assignment FROM team_seats WHERE revision = 2 AND key = 'plan'"));
        Assert.Equal("primary", Scalar(connection, "SELECT assignment FROM team_seats WHERE revision = 3 AND key = 'plan'"));
    }

    [Fact]
    public async Task ProposalsMustReferenceARecordedAttempt()
    {
        using (var factory = Start("Growth"))
        using (var client = factory.CreateClient())
        {
            using var response = await client.GetAsync("/api/growth");
            response.EnsureSuccessStatusCode();
        }

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO growth_proposals (attempt_id, run_id, title, evidence, change)
            VALUES ('missing', 'missing', 'title', 'evidence', 'change')
            """;
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    public void Dispose()
    {
        if (Directory.Exists(data))
        {
            Directory.Delete(data, recursive: true);
        }
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(data, "tokyows.db"),
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private WebApplicationFactory<Program> Start(string feature)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder => builder
            .UseSetting("Data:Directory", data)
            .UseSetting("Features:" + feature, "true"));
    }
}
