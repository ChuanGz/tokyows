using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TokyoWS.Tests;

public sealed class WorkbenchStorageTests : IDisposable
{
    private readonly string data = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task PlaygroundRunsKeepTheirTimelineAndDecisionsInRelatedTables()
    {
        using (var factory = Start("WorkflowPlayground"))
        using (var client = factory.CreateClient())
        {
            using var started = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
            using var decided = await client.PostAsJsonAsync(started.Headers.Location + "/decision", new { gate = "plan", approved = true });
            decided.EnsureSuccessStatusCode();
        }

        using var connection = Open("playground.db");
        Assert.Equal(1L, Scalar(connection, "SELECT MAX(version) FROM schema_migrations"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM run_decisions"));
        Assert.True((long)Scalar(connection, "SELECT COUNT(*) FROM run_events")! > 4);
        using var orphan = connection.CreateCommand();
        orphan.CommandText = "INSERT INTO run_decisions (run_id, gate, approved, decided_at) VALUES ('missing', 'plan', 1, 'now')";
        Assert.Throws<SqliteException>(() => orphan.ExecuteNonQuery());
    }

    [Fact]
    public async Task TheDemoWorkspaceCompletesAGoalTrackerRunWithTheBuiltInTeam()
    {
        using var factory = Start("Runs", "Team", "Flow", "Home");
        using var client = factory.WithWebHostBuilder(builder => builder.UseSetting("Workspace:Demo", "true")).CreateClient();

        var runs = await client.GetFromJsonAsync<JsonElement>("/api/runs");
        var run = Assert.Single(runs.EnumerateArray());
        Assert.Equal("Done", run.GetProperty("state").GetString());
        var team = await client.GetFromJsonAsync<JsonElement>("/api/team");
        var names = team.GetProperty("agents").EnumerateArray().Select(agent => agent.GetProperty("name").GetString() ?? string.Empty).ToArray();
        Assert.Equal(new[] { "Ren", "Rei", "Kai", "Aoi", "Sora", "Rin", string.Empty }, names);
        var flow = await client.GetFromJsonAsync<JsonElement>("/api/flow");
        Assert.Contains("design-approval", flow.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/runs")]
    [InlineData("/api/team")]
    [InlineData("/api/flow")]
    [InlineData("/api/pool")]
    [InlineData("/api/skills")]
    [InlineData("/api/work/sprints")]
    [InlineData("/api/connections")]
    [InlineData("/api/growth/proposals")]
    [InlineData("/api/overview")]
    [InlineData("/api/doctor")]
    [InlineData("/api/knowledge/sources")]
    public async Task DisabledEngineViewsReturnNotFound(string route)
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (!Directory.Exists(data))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(data, recursive: true);
    }

    private SqliteConnection Open(string file)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(data, file),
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

    private WebApplicationFactory<Program> Start(params string[] features)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Data:Directory", data);
            builder.UseSetting("Workspace:Workers", "0");
            foreach (var feature in features)
            {
                builder.UseSetting("Features:" + feature, "true");
            }
        });
    }
}
