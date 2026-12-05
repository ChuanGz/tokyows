using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace TokyoWS.Tests;

public sealed class GoalWorkflowTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("invalid")]
    public async Task DisabledWorkflowRejectsDirectRequests(string? setting)
    {
        using var factory = Start(setting);
        using var client = factory.CreateClient();
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/features");
        using var listing = await client.GetAsync("/api/goals");
        using var run = await client.PostAsync("/api/goals/reading-corner/run", content: null);
        var error = await run.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(capabilities.GetProperty("goalWorkflow").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, listing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, run.StatusCode);
        Assert.Equal("urn:tokyows:feature-disabled", error.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("reading-corner", true, 3)]
    [InlineData("balcony-garden", false, 2)]
    public async Task ReturnsOrderedEvidenceAndStopsOnFailure(string id, bool passed, int steps)
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/features");
        var samples = await client.GetFromJsonAsync<JsonElement>("/api/goals");
        using var response = await client.PostAsync($"/api/goals/{id}/run", content: null);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(capabilities.GetProperty("goalWorkflow").GetBoolean());
        Assert.Equal(2, samples.GetArrayLength());
        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(passed, report.GetProperty("passed").GetBoolean());
        Assert.Equal(steps, report.GetProperty("steps").GetArrayLength());
        Assert.NotEmpty(report.GetProperty("steps")[steps - 1].GetProperty("result").GetProperty("detail").GetString()!);
    }

    [Fact]
    public async Task UnknownSampleReturnsNotFound()
    {
        using var factory = Start("true");
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/goals/missing/run", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static WebApplicationFactory<Program> Start(string? value)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder => builder.UseSetting("Features:GoalWorkflow", value));
    }
}
