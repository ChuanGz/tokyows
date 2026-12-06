using System.Net;
using System.Text.Json;
using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Tests;
using static TokyoWS.Connectors.GitHub.Tests.GitHubTestKit;

namespace TokyoWS.Connectors.GitHub.Tests;

public sealed class GitHubIssueSyncTests : IDisposable
{
    private const string LabelsPath = "/repos/acme/shop/labels";
    private const string IssuesPath = "/repos/acme/shop/issues";
    private readonly string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tokyows-github-tests", Guid.NewGuid().ToString("N"));
    private readonly List<object> remote = [];

    public GitHubIssueSyncTests()
    {
        Directory.CreateDirectory(directory);
        Write("ECOM-01", "# ECOM-01 — Login\n\n**Type:** Story\n**Status:** Done\n\nUsers sign in.\n");
        Write("ECOM-02", "# ECOM-02 — Checkout\n\n**Type:** Story\n**Status:** To Do\n**Assignee:** Kai / Aoi\n**Blocked by:** ECOM-01, ECOM-03\n\nPay with card.\n");
        Write("ECOM-03", "# ECOM-03 — Cart\n\n**Type:** Tech Task\n**Status:** In Progress\n\nKeep items.\n");
        remote.Add(Issue(7, "ECOM-01: Login", state: "closed"));
    }

    [Fact]
    public async Task ExistingIssuesAreLinkedAndMissingOnesAreCreatedBlockersFirst()
    {
        var platform = Remote();

        var report = await new GitHubIssueSync(Connect(platform)).SyncFromDirectoryAsync(directory, CancellationToken.None);

        Assert.Null(report.Error);
        Assert.Equal((2, 1, 0), (report.Created, report.Linked, report.Failed));
        Assert.Equal(
            [("ECOM-01", GitHubSyncOutcome.Linked, 7), ("ECOM-03", GitHubSyncOutcome.Created, 20), ("ECOM-02", GitHubSyncOutcome.Created, 21)],
            report.Items.Select(item => (item.Key, item.Outcome, item.Number!.Value)));
        Assert.Equal("https://github.test/acme/shop/issues/21", report.Items[2].Url);

        var created = platform.Requests.Where(entry => Is(entry.Request, HttpMethod.Post, IssuesPath)).Select(entry => JsonDocument.Parse(entry.Body!).RootElement).ToList();
        Assert.Equal(2, created.Count);
        var checkout = created[1];
        Assert.Equal("ECOM-02: Checkout", checkout.GetProperty("title").GetString());
        Assert.Equal(
            "**Type:** Story\n**Status:** To Do\n**Assignee:** Kai / Aoi\n**Blocked by:** #7 (ECOM-01), #20 (ECOM-03)\n\nPay with card.",
            checkout.GetProperty("body").GetString());
        Assert.Equal(["type:story", "status:to-do"], checkout.GetProperty("labels").EnumerateArray().Select(label => label.GetString()));
        Assert.Equal(["type:tech-task", "status:in-progress"], created[0].GetProperty("labels").EnumerateArray().Select(label => label.GetString()));
    }

    [Fact]
    public async Task LabelsAreEnsuredFirstAndAlreadyExistingLabelsAreFine()
    {
        var platform = Remote();

        var report = await new GitHubIssueSync(Connect(platform)).SyncFromDirectoryAsync(directory, CancellationToken.None);

        var labelPosts = platform.Requests.Where(entry => Is(entry.Request, HttpMethod.Post, LabelsPath)).Select(entry => JsonDocument.Parse(entry.Body!).RootElement.GetProperty("name").GetString()).ToList();
        Assert.Equal(["type:tech-task", "status:in-progress", "type:story", "status:to-do"], labelPosts);
        var firstIssuePost = platform.Requests.FindIndex(entry => Is(entry.Request, HttpMethod.Post, IssuesPath));
        Assert.True(platform.Requests.FindLastIndex(entry => Is(entry.Request, HttpMethod.Post, LabelsPath)) < firstIssuePost);
        Assert.Equal(0, report.Failed);
    }

    [Fact]
    public async Task ASecondSyncLinksEverythingAndCreatesNothing()
    {
        await new GitHubIssueSync(Connect(Remote())).SyncFromDirectoryAsync(directory, CancellationToken.None);
        var again = Remote();

        var report = await new GitHubIssueSync(Connect(again)).SyncFromDirectoryAsync(directory, CancellationToken.None);

        Assert.Equal((0, 3, 0), (report.Created, report.Linked, report.Failed));
        Assert.DoesNotContain(again.Requests, entry => entry.Request.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ALabelThatCannotBeCreatedFailsOnlyTheItemsThatNeedIt()
    {
        var platform = Remote(label => label == "type:tech-task" ? (HttpStatusCode.Forbidden, "{\"message\":\"Must have admin rights\"}") : null);

        var report = await new GitHubIssueSync(Connect(platform)).SyncFromDirectoryAsync(directory, CancellationToken.None);

        var cart = Assert.Single(report.Items, item => item.Key == "ECOM-03");
        Assert.Equal(GitHubSyncOutcome.Failed, cart.Outcome);
        Assert.Contains("type:tech-task", cart.Message, StringComparison.Ordinal);
        Assert.Equal(GitHubSyncOutcome.Created, Assert.Single(report.Items, item => item.Key == "ECOM-02").Outcome);
        Assert.Equal("ECOM-02: Checkout", JsonDocument.Parse(Assert.Single(platform.Requests, entry => Is(entry.Request, HttpMethod.Post, IssuesPath)).Body!).RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task ADisabledConnectionOrMissingFolderReportsAnErrorWithoutCalls()
    {
        var platform = Remote();

        var disabled = await new GitHubIssueSync(Connect(platform, Options(enabled: false))).SyncFromDirectoryAsync(directory, CancellationToken.None);
        var missing = await new GitHubIssueSync(Connect(platform)).SyncFromDirectoryAsync(System.IO.Path.Combine(directory, "nope"), CancellationToken.None);

        Assert.Contains("disabled", disabled.Error, StringComparison.Ordinal);
        Assert.Contains("does not exist", missing.Error, StringComparison.Ordinal);
        Assert.Empty(disabled.Items);
        Assert.Empty(platform.Requests);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private void Write(string key, string markdown) => File.WriteAllText(System.IO.Path.Combine(directory, key + ".md"), markdown);

    private StubPlatform Remote(Func<string, (HttpStatusCode, string)?>? labelFailure = null)
    {
        var next = 20;
        StubPlatform? platform = null;
        platform = new StubPlatform(request =>
        {
            var body = platform!.Requests[^1].Body;
            if (Is(request, HttpMethod.Post, LabelsPath))
            {
                var name = JsonDocument.Parse(body!).RootElement.GetProperty("name").GetString()!;
                return labelFailure?.Invoke(name)
                    ?? (name.StartsWith("type:story", StringComparison.Ordinal)
                        ? (HttpStatusCode.UnprocessableEntity, "{\"message\":\"Validation Failed\",\"errors\":[{\"resource\":\"Label\",\"code\":\"already_exists\",\"field\":\"name\"}]}")
                        : (HttpStatusCode.Created, body!));
            }

            if (Is(request, HttpMethod.Post, IssuesPath))
            {
                var title = JsonDocument.Parse(body!).RootElement.GetProperty("title").GetString()!;
                var issue = Issue(next++, title);
                remote.Add(issue);
                return (HttpStatusCode.Created, JsonSerializer.Serialize(issue));
            }

            return Ok(remote.ToArray());
        });
        return platform;
    }
}
