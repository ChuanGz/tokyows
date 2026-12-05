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
