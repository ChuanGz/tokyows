using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TokyoWS.Tests;

public sealed class WorkbenchStorageTests : IDisposable
{
    private static readonly string[] DemoProposalStatuses = ["Active", "Evaluated"];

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
    public async Task TheDemoWorkspaceRunsTheGoalTrackerSprintWithTheBuiltInTeam()
    {
        using var factory = Start("Runs", "Team", "Flow", "Home");
        using var client = factory.WithWebHostBuilder(builder => builder.UseSetting("Workspace:Demo", "true")).CreateClient();

        var runs = await client.GetFromJsonAsync<JsonElement>("/api/runs");
        var states = runs.EnumerateArray().ToDictionary(WorkKey, run => run.GetProperty("state").GetString());
        Assert.Equal("Done", states["GOAL-1"]);
        Assert.Equal("Done", states["GOAL-2"]);
        Assert.Equal("Done", states["GOAL-3"]);
        Assert.Equal("Done", states["GOAL-5"]);
        Assert.Equal("Done", states["GOAL-6"]);
        Assert.Equal("Done", states["GOAL-7"]);
        Assert.Equal("AwaitingApproval", states["GOAL-4"]);
        var team = await client.GetFromJsonAsync<JsonElement>("/api/team");
        var names = team.GetProperty("agents").EnumerateArray().Select(agent => agent.GetProperty("name").GetString() ?? string.Empty).ToArray();
        Assert.Equal(new[] { "Ren", "Rei", "Kai", "Aoi", "Sora", "Rin", string.Empty }, names);
        var flow = await client.GetFromJsonAsync<JsonElement>("/api/flow");
        Assert.Contains("design-approval", flow.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDemoSprintRecordsReworkGuidanceLessonsAndGrowth()
    {
        using var factory = Start("Runs", "Knowledge", "Growth");
        using var client = factory.WithWebHostBuilder(builder => builder.UseSetting("Workspace:Demo", "true")).CreateClient();
        var runs = (await client.GetFromJsonAsync<JsonElement>("/api/runs")).EnumerateArray().ToDictionary(WorkKey, run => run.GetProperty("id").GetString());

        var progress = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runs["GOAL-3"]}");
        Assert.Equal("Round down", Assert.Single(progress.GetProperty("decisions").EnumerateArray()).GetProperty("choice").GetString());
        Assert.Equal("corrected", Assert.Single(progress.GetProperty("guidance").EnumerateArray()).GetProperty("feedbackVerdict").GetString());
        Assert.Contains(progress.GetProperty("findings").EnumerateArray(), finding => finding.GetProperty("disposition").GetString() == "rework:implement");
        Assert.Contains(progress.GetProperty("attempts").EnumerateArray(), attempt => attempt.GetProperty("state").GetString() == "Failed");

        var order = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runs["GOAL-2"]}");
        Assert.Contains(order.GetProperty("gates").EnumerateArray(), gate => gate.GetProperty("status").GetString() == "Rejected");
        Assert.Contains(order.GetProperty("questions").EnumerateArray(), question => question.GetProperty("status").GetString() == "Unresolved");
        Assert.All(order.GetProperty("alerts").EnumerateArray(), alert => Assert.Equal("Resolved", alert.GetProperty("status").GetString()));

        var scope = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runs["GOAL-5"]}");
        Assert.All(scope.GetProperty("attempts").EnumerateArray(), attempt => Assert.Equal("analyze", attempt.GetProperty("stageKey").GetString()));
        Assert.Equal("LastingImpact", Assert.Single(scope.GetProperty("decisions").EnumerateArray()).GetProperty("kind").GetString());

        var feedback = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runs["GOAL-6"]}");
        var stages = feedback.GetProperty("attempts").EnumerateArray().Select(attempt => attempt.GetProperty("stageKey").GetString()).ToList();
        Assert.True(stages.LastIndexOf("analyze") > stages.IndexOf("verify"), "Verify should send GOAL-6 back to Analyze.");
        Assert.Contains(feedback.GetProperty("questions").EnumerateArray(), question => question.GetProperty("toRole").GetString() == "analyst" && question.GetProperty("status").GetString() == "Answered");

        var regression = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runs["GOAL-7"]}");
        Assert.DoesNotContain(regression.GetProperty("attempts").EnumerateArray(), attempt => attempt.GetProperty("stageKey").GetString() is "design" or "implement");

        var lessons = await client.GetFromJsonAsync<JsonElement>("/api/knowledge/lessons");
        var kinds = lessons.EnumerateArray().Select(lesson => lesson.GetProperty("kind").GetString()).ToHashSet();
        Assert.Superset(new HashSet<string?> { "decision", "correction", "change-request" }, kinds);
        var search = await client.GetFromJsonAsync<JsonElement>("/api/knowledge?q=round%20down");
        Assert.Contains(search.GetProperty("hits").EnumerateArray(), hit => hit.GetProperty("source").GetString() == "Team lessons");

        var signals = (await client.GetFromJsonAsync<JsonElement>("/api/growth/signals")).EnumerateArray().Select(signal => signal.GetProperty("key").GetString()).ToList();
        Assert.Contains("recurring-failure:frontend-engineer@implement", signals);
        Assert.Contains("upstream-rework:implement", signals);
        Assert.Contains("team-lead-correction:team-lead", signals);
        var proposals = (await client.GetFromJsonAsync<JsonElement>("/api/growth/proposals")).EnumerateArray().Select(proposal => proposal.GetProperty("status").GetString()).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(DemoProposalStatuses, proposals);
    }

    [Fact]
    public async Task ARestartedDemoKeepsItsRunsAndDoesNotStartTheSprintAgain()
    {
        using (var factory = Start("Runs"))
        using (var client = factory.WithWebHostBuilder(builder => builder.UseSetting("Workspace:Demo", "true")).CreateClient())
        {
            Assert.Equal(7, (await client.GetFromJsonAsync<JsonElement>("/api/runs")).GetArrayLength());
        }

        SqliteConnection.ClearAllPools();
        using (var factory = Start("Runs"))
        using (var client = factory.WithWebHostBuilder(builder => builder.UseSetting("Workspace:Demo", "true")).CreateClient())
        {
            Assert.Equal(7, (await client.GetFromJsonAsync<JsonElement>("/api/runs")).GetArrayLength());
        }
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

    private static string WorkKey(JsonElement run) =>
        run.GetProperty("workItem").GetProperty("reference").GetProperty("key").GetString() ?? string.Empty;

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
