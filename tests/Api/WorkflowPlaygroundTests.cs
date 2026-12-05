using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TokyoWS.Tests;

public sealed class WorkflowPlaygroundTests : IDisposable
{
    private const string Samples = "/api/playground/samples";
    private readonly string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("invalid")]
    public async Task DisabledPlaygroundRejectsDirectRequests(string? setting)
    {
        using var factory = Start(setting);
        using var client = factory.CreateClient();
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/features");
        using var listing = await client.GetAsync(Samples);
        using var run = await client.PostAsync($"{Samples}/status-label/runs", content: null);
        using var decision = await client.PostAsJsonAsync($"/api/playground/runs/{Guid.NewGuid()}/decision", new { gate = "plan", approved = true });
        var error = await decision.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(capabilities.GetProperty("workflowPlayground").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, listing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, run.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, decision.StatusCode);
        Assert.Equal("urn:tokyows:feature-disabled", error.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("status-label", "passed", 5)]
    [InlineData("missing-evidence", "stopped", 4)]
    public async Task ApprovalResumesTheStoredRunAndPreservesItsEvidence(string id, string state, int count)
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/features");
        var samples = await client.GetFromJsonAsync<JsonElement>(Samples);
        using var started = await client.PostAsync($"{Samples}/{id}/runs", content: null);
        var location = started.Headers.Location!.ToString();
        using var stale = await client.PostAsJsonAsync(location + "/decision", new { gate = "old-gate", approved = true });
        var pending = await client.GetFromJsonAsync<JsonElement>(location);
        using var approved = await client.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = true });
        var complete = await approved.Content.ReadFromJsonAsync<JsonElement>();
        using var repeat = await client.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = true });
        using var conflict = await client.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = false });

        Assert.True(capabilities.GetProperty("workflowPlayground").GetBoolean());
        Assert.Equal(2, samples.GetArrayLength());
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("awaitingApproval", GetReport(pending).GetProperty("state").GetString());
        Assert.Equal("plan", GetReport(pending).GetProperty("gate").GetString());
        Assert.Equal(2, GetReport(pending).GetProperty("steps").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var report = GetReport(complete);
        Assert.Equal(state, report.GetProperty("state").GetString());
        var steps = report.GetProperty("steps");
        Assert.Equal(count, steps.GetArrayLength());
        Assert.Equal("implementation", steps[2].GetProperty("key").GetString());
        Assert.Equal("verification", steps[3].GetProperty("key").GetString());
        Assert.NotEmpty(steps[3].GetProperty("result").GetProperty("detail").GetString()!);
        Assert.Equal(await approved.Content.ReadAsStringAsync(), await repeat.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task RejectionStopsBeforeImplementation()
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        using var started = await client.PostAsync($"{Samples}/status-label/runs", content: null);
        var location = started.Headers.Location!.ToString();
        using var invalid = await client.PostAsJsonAsync(location + "/decision", new { });
        using var rejected = await client.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = false });
        var response = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        var report = GetReport(response);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("rejected", report.GetProperty("state").GetString());
        Assert.Equal(2, report.GetProperty("steps").GetArrayLength());
    }

    [Fact]
    public async Task UnknownSamplesAndRunsReturnNotFound()
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        using var sample = await client.PostAsync($"{Samples}/missing/runs", content: null);
        using var run = await client.GetAsync($"/api/playground/runs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, sample.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, run.StatusCode);
    }

    [Fact]
    public async Task AnUnavailableStoreReturnsARecoverableError()
    {
        await File.WriteAllTextAsync(directory, "fixture");
        using var factory = Start("true");
        using var client = factory.CreateClient();
        using var response = await client.PostAsync($"{Samples}/status-label/runs", content: null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain(directory, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PendingRunResumesAfterRestartWithItsEarlierEvidence()
    {
        string location;
        Guid attempt;
        using (var first = Start("true", history: true))
        using (var client = first.CreateClient())
        {
            using var started = await client.PostAsync($"{Samples}/status-label/runs", content: null);
            location = started.Headers.Location!.ToString();
            var run = await started.Content.ReadFromJsonAsync<JsonElement>();
            var timeline = run.GetProperty("timeline");
            attempt = timeline[1].GetProperty("attemptId").GetGuid();
        }

        using var restarted = Start("true", history: true);
        using var resumed = restarted.CreateClient();
        var previous = await resumed.GetFromJsonAsync<JsonElement>("/api/history/runs");
        Assert.Single(previous.EnumerateArray());
        using var decision = await resumed.PostAsJsonAsync(location + "/decision", new { gate = "plan", approved = true });
        decision.EnsureSuccessStatusCode();
        var updated = await decision.Content.ReadFromJsonAsync<JsonElement>();
        var events = updated.GetProperty("timeline");
        Assert.Equal(attempt, events[1].GetProperty("attemptId").GetGuid());
        Assert.Equal("Plan approved", events[4].GetProperty("label").GetString());
        Assert.Equal(events.GetArrayLength(), events.EnumerateArray().Select(item => item.GetProperty("sequence").GetInt32()).Distinct().Count());
        Assert.Equal("passed", GetReport(updated).GetProperty("state").GetString());
    }

    [Fact]
    public async Task DirectHistoryRequestsRespectTheirOwnToggle()
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/history/runs");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        File.Delete(directory);
    }

    private static JsonElement GetReport(JsonElement run) => run.GetProperty("report");

    private WebApplicationFactory<Program> Start(string? value, bool history = false)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder => builder
            .UseSetting("Features:WorkflowPlayground", value)
            .UseSetting("Features:RunHistory", history ? "true" : "false")
            .UseSetting("Data:Directory", directory));
    }
}
