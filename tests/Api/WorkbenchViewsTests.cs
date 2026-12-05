using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace TokyoWS.Tests;

public sealed class WorkbenchViewsTests : IDisposable
{
    private readonly string data = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task HomeCountsActualPendingRuns()
    {
        using var factory = Start("Home", "WorkflowPlayground");
        using var client = factory.CreateClient();
        using var started = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/home");
        Assert.Equal(1, dashboard.GetProperty("total").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("waiting").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("completed").GetInt32());
        Assert.Single(dashboard.GetProperty("recent").EnumerateArray());
    }

    [Fact]
    public async Task DisabledHomeCannotBeOpenedDirectly()
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/home");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task NewFlowVersionOnlyChangesFutureRuns()
    {
        using var factory = Start("Flow", "WorkflowPlayground");
        using var client = factory.CreateClient();
        using var original = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        using var saved = await client.PutAsJsonAsync("/api/flow", new { revision = 1, feedback = false });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var stale = await client.PutAsJsonAsync("/api/flow", new { revision = 1, feedback = true });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var later = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        var earlierReport = await Finish(client, original.Headers.Location!);
        var laterReport = await Finish(client, later.Headers.Location!);
        Assert.Equal(5, earlierReport.GetProperty("steps").GetArrayLength());
        Assert.Equal(4, laterReport.GetProperty("steps").GetArrayLength());
    }

    private static async Task<JsonElement> Finish(HttpClient client, Uri location)
    {
        using var response = await client.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = true });
        response.EnsureSuccessStatusCode();
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        return report.GetProperty("report");
    }

    [Fact]
    public async Task TeamAssignmentPersistsAndRejectsAStaleRevision()
    {
        using (var factory = Start("Team"))
        using (var client = factory.CreateClient())
        {
            using var saved = await client.PutAsJsonAsync("/api/team/plan", new { revision = 1, assignment = "backup" });
            using var conflict = await client.PutAsJsonAsync("/api/team/plan", new { revision = 1, assignment = "primary" });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        using var restarted = Start("Team");
        using var reader = restarted.CreateClient();
        var roster = await reader.GetFromJsonAsync<JsonElement>("/api/team");
        var plan = Assert.Single(roster.GetProperty("seats").EnumerateArray(), seat => seat.GetProperty("key").GetString() == "plan");
        Assert.Equal("backup", plan.GetProperty("assignment").GetString());
    }

    [Fact]
    public async Task PoolUsesFallbackAndBlocksNewRunsWhenAllCandidatesAreOffline()
    {
        using var factory = Start("Pool", "WorkflowPlayground");
        using var client = factory.CreateClient();
        using var primary = await client.PutAsJsonAsync("/api/pool/primary", new { revision = 1, available = false });
        primary.EnsureSuccessStatusCode();
        using var started = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var run = await started.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Backup replay", run.GetProperty("timeline")[0].GetProperty("detail").GetString()!, StringComparison.Ordinal);

        using var backup = await client.PutAsJsonAsync("/api/pool/backup", new { revision = 2, available = false });
        backup.EnsureSuccessStatusCode();
        using var blocked = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
    }

    [Fact]
    public async Task OfficeProjectsThePendingGateOntoTheAssignedStation()
    {
        using var factory = Start("Office", "Team", "WorkflowPlayground");
        using var client = factory.CreateClient();
        using var assigned = await client.PutAsJsonAsync("/api/team/plan", new { revision = 1, assignment = "backup" });
        assigned.EnsureSuccessStatusCode();
        using var started = await client.PostAsync("/api/playground/samples/status-label/runs", content: null);
        started.EnsureSuccessStatusCode();

        var office = await client.GetFromJsonAsync<JsonElement>("/api/office");
        var desk = Assert.Single(office.GetProperty("stations").EnumerateArray(), item => item.GetProperty("key").GetString() == "plan");
        Assert.Equal("waiting", desk.GetProperty("state").GetString());
        Assert.Equal("backup", desk.GetProperty("assignment").GetString());
        Assert.Equal("Show the next milestone", desk.GetProperty("work").GetString());
    }

    [Fact]
    public async Task GrowthRetainsTheFailedAttemptAndHumanDecision()
    {
        using var factory = Start("Growth", "WorkflowPlayground");
        using var client = factory.CreateClient();
        using var started = await client.PostAsync("/api/playground/samples/missing-evidence/runs", content: null);
        var run = await started.Content.ReadFromJsonAsync<JsonElement>();
        var id = run.GetProperty("id").GetGuid();
        var report = await Finish(client, started.Headers.Location!);
        Assert.Equal("stopped", report.GetProperty("state").GetString());

        var growth = await client.GetFromJsonAsync<JsonElement>("/api/growth");
        var source = Assert.Single(growth.GetProperty("sources").EnumerateArray());
        using var drafted = await client.PostAsJsonAsync("/api/growth/proposals", new { runId = id, change = "Keep the completed rows visible." });
        var proposal = await drafted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(source.GetProperty("attemptId").GetGuid(), proposal.GetProperty("id").GetGuid());
        var endpoint = $"/api/growth/proposals/{proposal.GetProperty("id").GetGuid()}/decision";
        using var accepted = await client.PostAsJsonAsync(endpoint, new { accepted = true });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using var conflict = await client.PostAsJsonAsync(endpoint, new { accepted = false });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Theory]
    [InlineData("flow")]
    [InlineData("team")]
    [InlineData("pool")]
    [InlineData("office")]
    [InlineData("growth")]
    public async Task DisabledWorkbenchViewsReturnNotFound(string route)
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/" + route);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose()
    {
        if (Directory.Exists(data))
        {
            Directory.Delete(data, recursive: true);
        }
    }

    private WebApplicationFactory<Program> Start(params string[] features)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Data:Directory", data);
            foreach (var feature in features)
            {
                builder.UseSetting("Features:" + feature, "true");
            }
        });
    }
}
