using System.Net;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Tests;
using static TokyoWS.Connectors.GitHub.Tests.GitHubTestKit;

namespace TokyoWS.Connectors.GitHub.Tests;

public sealed class GitHubConnectorTests
{
    private const string IssuesPath = "/repos/acme/shop/issues";

    [Fact]
    public async Task AKeyedIssueBecomesAWorkItemWithFieldsCommentsAndGitHubHeaders()
    {
        var platform = new StubPlatform(request => Path(request) switch
        {
            var path when path.StartsWith(IssuesPath + "/7/comments", StringComparison.Ordinal) =>
                Ok(new[] { new { user = new { login = "aoi" }, created_at = "2026-12-01T09:00:00Z", body = "Use OAuth." } }),
            _ => Ok(new[]
            {
                Issue(7, "ECOM-01: Login page", body: "Users sign in.", labels: ["type:story", "status:in-progress", "web"], assignees: ["kai", "aoi"]),
                PullRequest(8, "ECOM-01: Login page implementation"),
            }),
        });

        var result = await new GitHubConnector(Connect(platform)).GetAsync("ECOM-01", CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = result.Value!;
        Assert.Equal(new WorkReference("github", "ECOM-01"), item.Reference);
        Assert.Equal("Login page", item.Title);
        Assert.Equal("Users sign in.", item.Description);
        Assert.Equal("https://github.test/acme/shop/issues/7", item.Url);
        Assert.Equal("in-progress", item.Fields["Status"]);
        Assert.Equal("story", item.Fields["Type"]);
        Assert.Equal("kai / aoi", item.Fields["Assignee"]);
        Assert.Equal("7", item.Fields["Number"]);
        Assert.Equal("type:story, status:in-progress, web", item.Fields["Labels"]);
        Assert.Equal("Use OAuth.", Assert.Single(item.Comments).Body);

        var request = platform.Requests[0].Request;
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal(Token, request.Headers.Authorization.Parameter);
        Assert.Equal("application/vnd.github+json", Assert.Single(request.Headers.Accept).MediaType);
        Assert.Equal("2022-11-28", Assert.Single(request.Headers.GetValues("X-GitHub-Api-Version")));
        Assert.Equal("TokyoWS", Assert.Single(request.Headers.UserAgent).Product!.Name);
        Assert.Equal(IssuesPath + "?state=all&per_page=100&page=1", Path(request));
    }

    [Theory]
    [InlineData("12")]
    [InlineData("#12")]
    [InlineData("GH-12")]
    public async Task NumberedLookupsFetchTheIssueDirectly(string key)
    {
        var platform = new StubPlatform(request => Path(request).Contains("/comments", StringComparison.Ordinal)
            ? Ok(Array.Empty<object>())
            : Ok(Issue(12, "Fix typo", state: "closed")));

        var item = (await new GitHubConnector(Connect(platform)).GetAsync(key, CancellationToken.None)).Value!;

        Assert.Equal("GH-12", item.Reference.Key);
        Assert.Equal("Closed", item.Fields["Status"]);
        Assert.Equal(IssuesPath + "/12", Path(platform.Requests[0].Request));
    }

    [Fact]
    public async Task APullRequestIsNotAnIssue()
    {
        var platform = new StubPlatform(_ => Ok(PullRequest(4, "Refactor")));

        var result = await new GitHubConnector(Connect(platform)).GetAsync("#4", CancellationToken.None);

        Assert.Equal(ConnectorErrorKind.NotFound, result.Error!.Kind);
    }

    [Fact]
    public async Task IssueListsArePagedUntilAShortPageAndSkipPullRequests()
    {
        var firstPage = Enumerable.Range(1, 100).Select(number => number % 10 == 0 ? PullRequest(number, $"PR {number}") : Issue(number, $"ECOM-{number}: Item {number}")).ToArray();
        var platform = new StubPlatform(request => Path(request).EndsWith("page=1", StringComparison.Ordinal)
            ? Ok(firstPage)
            : Ok(new[] { Issue(101, "Last one") }));

        var issues = (await new GitHubConnector(Connect(platform)).IssuesAsync(GitHubConnector.OpenSprintId, CancellationToken.None)).Value!;

        Assert.Equal(91, issues.Count);
        Assert.Equal("GH-101", issues[^1].Reference.Key);
        Assert.Equal(
            [IssuesPath + "?state=all&per_page=100&page=1", IssuesPath + "?state=all&per_page=100&page=2"],
            platform.Requests.Select(entry => Path(entry.Request)));
    }

    [Fact]
    public async Task SprintsAreTheOpenIssuesPlusEachOpenMilestone()
    {
        var platform = new StubPlatform(_ => Ok(new[] { new { number = 2, title = "Release 1", due_on = "2026-12-20T00:00:00Z" } }));

        var sprints = (await new GitHubConnector(Connect(platform)).SprintsAsync(CancellationToken.None)).Value!;

        Assert.Equal(["open", "milestone-2"], sprints.Select(sprint => sprint.Id));
        Assert.Equal("Open GitHub issues", sprints[0].Name);
        Assert.All(sprints, sprint => Assert.Equal("active", sprint.State));
        Assert.Equal("Release 1", sprints[1].Name);
        Assert.Equal("/repos/acme/shop/milestones?state=open&per_page=100&page=1", Path(platform.Requests[0].Request));
    }

    [Fact]
    public async Task SprintIssuesCarryFieldsAndBlockersResolvedToKeys()
    {
        var platform = new StubPlatform(_ => Ok(new[]
        {
            Issue(3, "ECOM-01: Login", state: "closed", milestone: 2),
            Issue(4, "ECOM-02: Cart", labels: ["type:story", "status:to-do"], assignees: ["kai"], milestone: 2, body: "**Blocked by:** #3 (ECOM-01)"),
            Issue(5, "Checkout", body: "Blocked by: #3, #4", milestone: 2),
            Issue(6, "ECOM-04: Elsewhere"),
        }));
        var github = new GitHubConnector(Connect(platform));

        var issues = (await github.IssuesAsync("milestone-2", CancellationToken.None)).Value!;

        Assert.Equal(["ECOM-01", "ECOM-02", "GH-5"], issues.Select(issue => issue.Reference.Key));
        Assert.Equal("Closed", issues[0].Status);
        Assert.Equal(new SprintIssue(issues[1].Reference, "Cart", "to-do", "kai", "story", issues[1].BlockedBy), issues[1]);
        Assert.Equal(["ECOM-01"], issues[1].BlockedBy);
        Assert.Equal(["ECOM-01", "ECOM-02"], issues[2].BlockedBy);
        Assert.Equal(ConnectorErrorKind.NotFound, (await github.IssuesAsync("sprint-9", CancellationToken.None)).Error!.Kind);
    }

    [Fact]
    public async Task ConfiguredLabelsFilterSprintIssues()
    {
        var platform = new StubPlatform(_ => Ok(new[]
        {
            Issue(1, "ECOM-01: Tagged", labels: ["TokyoWS", "web"]),
            Issue(2, "ECOM-02: Untagged", labels: ["web"]),
        }));

        var issues = (await new GitHubConnector(Connect(platform, Options(labels: ["tokyows"]))).IssuesAsync("open", CancellationToken.None)).Value!;

        Assert.Equal("ECOM-01", Assert.Single(issues).Reference.Key);
    }

    [Theory]
    [InlineData(false, "acme", "shop", GitHubTestKit.Token, ConnectorErrorKind.Invalid)]
    [InlineData(true, "", "shop", GitHubTestKit.Token, ConnectorErrorKind.Invalid)]
    [InlineData(true, "acme", " ", GitHubTestKit.Token, ConnectorErrorKind.Invalid)]
    [InlineData(true, "acme", "shop", null, ConnectorErrorKind.Unauthorized)]
    public async Task DisabledOrMisconfiguredConnectionsFailBeforeAnyCall(bool enabled, string owner, string repository, string? token, ConnectorErrorKind expected)
    {
        var platform = new StubPlatform(_ => Ok(Issue(1, "Never")));
        var github = new GitHubConnector(Connect(platform, Options(enabled, owner, repository), token));

        var item = await github.GetAsync("1", CancellationToken.None);
        var sprints = await github.SprintsAsync(CancellationToken.None);

        Assert.Equal(expected, item.Error!.Kind);
        Assert.Equal(expected, sprints.Error!.Kind);
        Assert.Equal("github", item.Error.Connector);
        Assert.NotEmpty(item.Error.Message);
        Assert.Empty(platform.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ConnectorErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, ConnectorErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound, ConnectorErrorKind.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, ConnectorErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.BadGateway, ConnectorErrorKind.Unavailable)]
    public async Task GitHubFailuresMapToSharedErrorKinds(HttpStatusCode status, ConnectorErrorKind expected)
    {
        var github = new GitHubConnector(Connect(new StubPlatform(_ => (status, "{}"))));

        Assert.Equal(expected, (await github.GetAsync("ECOM-01", CancellationToken.None)).Error!.Kind);
    }

    [Fact]
    public async Task AnUnknownKeyIsNotFoundAndGarbageIsInvalid()
    {
        var github = new GitHubConnector(Connect(new StubPlatform(_ => Ok(new[] { Issue(1, "ECOM-01: Only") }))));

        Assert.Equal(ConnectorErrorKind.NotFound, (await github.GetAsync("ECOM-02", CancellationToken.None)).Error!.Kind);
        Assert.Equal(ConnectorErrorKind.Invalid, (await github.GetAsync("not a key", CancellationToken.None)).Error!.Kind);
    }
}
