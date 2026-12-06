using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace TokyoWS.Tests;

public sealed class ProjectSetupTests : IDisposable
{
    private static readonly string Leaked = "ghp_" + Guid.NewGuid().ToString("N");

    private readonly string folder = Path.Combine(Path.GetTempPath(), "tokyows-project-tests", Guid.NewGuid().ToString("N"));

    private string Data => Path.Combine(folder, "data");

    [Fact]
    public async Task WithoutAProjectOnlyProjectSetupIsAvailable()
    {
        using var factory = Start();
        using var client = factory.CreateClient();

        var features = await client.GetFromJsonAsync<JsonElement>("/api/features");
        var projects = await client.GetFromJsonAsync<JsonElement>("/api/projects");
        using var runs = await client.GetAsync("/api/runs");

        Assert.Equal(JsonValueKind.Null, features.GetProperty("project").ValueKind);
        Assert.False(features.GetProperty("runs").GetBoolean());
        Assert.Equal(0, projects.GetProperty("projects").GetArrayLength());
        Assert.Equal(folder, projects.GetProperty("defaultParent").GetString());
        Assert.Equal(HttpStatusCode.NotFound, runs.StatusCode);
    }

    [Fact]
    public async Task CreatingAProjectBuildsItsFolderAndRegistersIt()
    {
        using var factory = Start();
        using var client = factory.CreateClient();

        using var invalid = await client.PostAsJsonAsync("/api/projects", new { key = "e", name = "Shop" });
        using var created = await client.PostAsJsonAsync("/api/projects", new { key = "ecom", name = "Commerce System" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        created.EnsureSuccessStatusCode();
        var root = Path.Combine(folder, "ECOM");
        Assert.True(File.Exists(Path.Combine(root, "project.db")));
        Assert.True(Directory.Exists(Path.Combine(root, "repos")));
        Assert.True(Directory.Exists(Path.Combine(root, "work-items")));
        Assert.Equal(["project.db", "repos", "work-items"], Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName).Where(name => !name!.StartsWith("project.db-", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        using var registry = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(Data, "projects.json")));
        Assert.Equal("ECOM", registry.RootElement.GetProperty("current").GetString());
        Assert.Equal(root, Assert.Single(registry.RootElement.GetProperty("projects").EnumerateArray()).GetProperty("root").GetString());
    }

    [Fact]
    public async Task AnOpenProjectKeepsRepositoriesWorkItemsAndIntegrationsInItsDatabase()
    {
        var root = await CreateProjectAsync("ECOM");
        var repository = InitRepository(Path.Combine(folder, "commerce-system"));
        using var factory = Start(root);
        using var client = factory.CreateClient();

        var features = await client.GetFromJsonAsync<JsonElement>("/api/features");
        Assert.Equal("ECOM", features.GetProperty("project").GetProperty("key").GetString());
        Assert.True(features.GetProperty("runs").GetBoolean());

        using var notGit = await client.PostAsJsonAsync("/api/project/repositories", new { key = "docs", path = folder });
        using var linked = await client.PostAsJsonAsync("/api/project/repositories", new { key = "commerce-system", path = repository });
        using var duplicate = await client.PostAsJsonAsync("/api/project/repositories", new { key = "commerce-system", path = repository });
        using var workItems = await client.PutAsJsonAsync("/api/project/work-items", new { provider = "github", repository = "commerce-system" });
        using var token = await client.PutAsJsonAsync("/api/project/integrations/github", new { enabled = true, settings = new { owner = "acme", repository = "shop", token = Leaked } });
        using var github = await client.PutAsJsonAsync("/api/project/integrations/github", new { enabled = true, settings = new { owner = "acme", repository = "shop", tokenEnv = "SHOP_TOKEN" } });
        using var guidance = await client.PutAsJsonAsync("/api/project/team-lead/knowledge.md", new { content = "# Rules\n\nPrefer small changes." });

        Assert.Equal(HttpStatusCode.BadRequest, notGit.StatusCode);
        linked.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, workItems.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, token.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, github.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, guidance.StatusCode);

        var project = await client.GetFromJsonAsync<JsonElement>("/api/project");
        var saved = Assert.Single(project.GetProperty("repositories").EnumerateArray());
        Assert.Equal(repository, saved.GetProperty("path").GetString());
        Assert.Equal("main", saved.GetProperty("defaultBranch").GetString());
        Assert.Equal("online", project.GetProperty("workItems").GetProperty("mode").GetString());
        Assert.Equal("SHOP_TOKEN", project.GetProperty("integrations").GetProperty("github").GetProperty("settings").GetProperty("tokenEnv").GetString());
        Assert.Contains(project.GetProperty("teamLead").EnumerateArray(), document => document.GetProperty("content").GetString()!.Contains("Prefer small changes.", StringComparison.Ordinal));
        Assert.True(project.GetProperty("changesPending").GetBoolean());
        var status = await client.GetFromJsonAsync<JsonElement>("/api/project/repositories/commerce-system/status");
        Assert.True(status.GetProperty("clean").GetBoolean());
    }

    [Fact]
    public async Task AReloadedProjectUsesItsSavedRepositories()
    {
        var root = await CreateProjectAsync("ECOM");
        var repository = InitRepository(Path.Combine(folder, "shop"));
        using (var factory = Start(root))
        using (var client = factory.CreateClient())
        {
            (await client.PostAsJsonAsync("/api/project/repositories", new { key = "shop", path = repository })).EnsureSuccessStatusCode();
        }

        SqliteConnection.ClearAllPools();
        using var reloaded = Start(root);
        using var again = reloaded.CreateClient();
        var connections = await again.GetFromJsonAsync<JsonElement>("/api/connections");

        Assert.Contains(connections.GetProperty("connections").EnumerateArray(), connection => connection.GetProperty("name").GetString() == "shop");
    }

    public void Dispose()
    {
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            SqliteConnection.ClearAllPools();
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (attempt < 10 && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    private async Task<string> CreateProjectAsync(string key)
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/projects", new { key, name = "Commerce System" })).EnsureSuccessStatusCode();
        SqliteConnection.ClearAllPools();
        return Path.Combine(folder, key);
    }

    private static string InitRepository(string path)
    {
        Directory.CreateDirectory(path);
        Git(path, "init", "-b", "main");
        Git(path, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "--allow-empty", "-m", "Baseline");
        return path;
    }

    private static void Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public async Task RequestsAddressedToAnotherHostAreRefused()
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/projects");
        request.Headers.Host = "attacker.example";

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.MisdirectedRequest, response.StatusCode);
    }

    [Fact]
    public async Task CrossSiteRequestsCannotChangeState()
    {
        using var factory = Start();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/projects") { Content = JsonContent.Create(new { key = "ecom", name = "Commerce" }) };
        request.Headers.Add("Origin", "https://attacker.example");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(Directory.Exists(Path.Combine(folder, "ECOM")));
    }

    [Fact]
    public async Task AConfiguredOperatorTokenGuardsEveryChange()
    {
        using var factory = Start(operatorToken: "s3cret");
        using var client = factory.CreateClient();

        using var missing = await client.PostAsJsonAsync("/api/projects", new { key = "e", name = "Commerce" });
        using var read = await client.GetAsync("/api/projects");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/projects") { Content = JsonContent.Create(new { key = "e", name = "Commerce" }) };
        request.Headers.Add("X-TokyoWS-Operator-Token", "s3cret");
        request.Headers.Add("Origin", "http://127.0.0.1:5173");
        using var reachesTheEndpoint = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reachesTheEndpoint.StatusCode);
    }

    [Fact]
    public async Task OperatorGrantsAndRevocationsAreServedWithTheirAuditTrail()
    {
        var root = await CreateProjectAsync("PERM");
        using var factory = Start(root);
        using var client = factory.CreateClient();
        var cache = Path.Combine(folder, "shared-cache");

        using var refused = await client.PostAsJsonAsync("/api/permissions", new { roleKey = "backend-engineer", kind = "command", value = "npm ci && curl x", scope = "project" });
        using var granted = await client.PostAsJsonAsync("/api/permissions", new { roleKey = "backend-engineer", kind = "directory", value = cache, scope = "project", note = "Shared cache." });
        var id = (await granted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("permission").GetProperty("id").GetString();
        using var revoked = await client.PostAsJsonAsync($"/api/permissions/{id}/revoke", new { reason = "Done." });
        using var again = await client.PostAsJsonAsync($"/api/permissions/{id}/revoke", new { reason = "Done." });
        using var missing = await client.PostAsJsonAsync("/api/permissions/perm_none/decide", new { grant = true });
        var listed = await client.GetFromJsonAsync<JsonElement>("/api/permissions");
        var audit = await client.GetFromJsonAsync<JsonElement>("/api/permissions/audit");

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("Revoked", listed.GetProperty("permissions")[0].GetProperty("status").GetString());
        Assert.True(audit.GetProperty("intact").GetBoolean());
        Assert.Equal(["granted", "revoked"], audit.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("action").GetString()));
    }

    private WebApplicationFactory<Program> Start(string? project = null, string? operatorToken = null)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(builder =>
        {
            if (operatorToken is not null)
            {
                builder.UseSetting("Workspace:Operator:Token", operatorToken);
            }

            builder.UseSetting("Data:Directory", Data);
            builder.UseSetting("Projects:Parent", folder);
            builder.UseSetting("Workspace:Workers", "0");
            if (project is not null)
            {
                builder.UseSetting("Project:Root", project);
            }
        });
    }
}
