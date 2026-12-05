using System.Net;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Jira.Client;
using TokyoWS.Connectors.Tests;

namespace TokyoWS.Connectors.Jira.Tests;

public sealed class JiraConnectorTests
{
    private const string Issue = """
        {
          "key": "GOAL-123",
          "fields": {
            "summary": "Bulk discount",
            "description": "Orders of 10+ units get 5 % off.",
            "status": { "name": "In Progress" },
            "issuetype": { "name": "Story" },
            "labels": ["pricing", "sales"],
            "comment": { "comments": [ { "author": { "displayName": "Sales" }, "created": "2026-11-30T09:00:00.000+0100", "body": "Cap at 100 CHF." } ] }
          }
        }
        """;

    [Fact]
    public async Task AnIssueBecomesAWorkItemWithItsLinkFieldsAndComments()
    {
        var platform = new StubPlatform(_ => (HttpStatusCode.OK, Issue));
        var jira = new JiraConnector(StubPlatform.Client("jira", platform, [JiraConnector.Read]));

        var result = await jira.GetAsync("GOAL-123", CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = result.Value!;
        Assert.Equal(new WorkReference("jira", "GOAL-123"), item.Reference);
        Assert.Equal("Bulk discount", item.Title);
        Assert.Equal("https://platform.example/browse/GOAL-123", item.Url);
        Assert.Equal("Story", item.Fields["type"]);
        Assert.Equal("pricing, sales", item.Fields["labels"]);
        Assert.Equal("Cap at 100 CHF.", Assert.Single(item.Comments).Body);

        var request = Assert.Single(platform.Requests).Request;
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.StartsWith("/rest/api/2/issue/GOAL-123", request.RequestUri!.PathAndQuery, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ConnectorErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound, ConnectorErrorKind.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, ConnectorErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.BadGateway, ConnectorErrorKind.Unavailable)]
    public async Task PlatformFailuresMapToSharedErrorKinds(HttpStatusCode status, ConnectorErrorKind expected)
    {
        var jira = new JiraConnector(StubPlatform.Client("jira", new StubPlatform(_ => (status, "{}")), [JiraConnector.Read]));

        var result = await jira.GetAsync("GOAL-1", CancellationToken.None);

        Assert.Equal(expected, result.Error!.Kind);
    }

    [Fact]
    public async Task ADisabledConnectionOrAMissingTokenFailsBeforeAnyCall()
    {
        var platform = new StubPlatform(_ => (HttpStatusCode.OK, Issue));

        var disabled = await new JiraConnector(StubPlatform.Client("jira", platform, [JiraConnector.Read], enabled: false)).GetAsync("GOAL-1", CancellationToken.None);
        var noToken = await new JiraConnector(StubPlatform.Client("jira", platform, [JiraConnector.Read], withToken: false)).GetAsync("GOAL-1", CancellationToken.None);
        var notKey = await new JiraConnector(StubPlatform.Client("jira", platform, [JiraConnector.Read])).GetAsync("not a key", CancellationToken.None);

        Assert.Equal(ConnectorErrorKind.Invalid, disabled.Error!.Kind);
        Assert.Equal(ConnectorErrorKind.Unauthorized, noToken.Error!.Kind);
        Assert.Equal(ConnectorErrorKind.Invalid, notKey.Error!.Kind);
        Assert.Empty(platform.Requests);
    }
}
