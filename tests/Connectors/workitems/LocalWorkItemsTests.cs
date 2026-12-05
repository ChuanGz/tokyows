using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.WorkItems.Client;

namespace TokyoWS.Connectors.WorkItems.Tests;

public sealed class LocalWorkItemsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "tokyows-workitems-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalWorkItems items;

    public LocalWorkItemsTests()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "DEMO-1.md"), "# Bulk discount\n\nOrders of 10+ units get 5 % off.\n");
        items = new LocalWorkItems(new ConnectorsOptions { RootDirectory = directory, WorkspacesDirectory = directory, LocalWorkItemsDirectory = directory });
    }

    [Fact]
    public async Task TheFirstHeadingIsTheTitleAndTheRestIsTheDescription()
    {
        var item = (await items.GetAsync("DEMO-1", CancellationToken.None)).Value!;

        Assert.Equal(new WorkReference("local", "DEMO-1"), item.Reference);
        Assert.Equal("Bulk discount", item.Title);
        Assert.Equal("Orders of 10+ units get 5 % off.", item.Description);
    }

    [Theory]
    [InlineData("DEMO-2", ConnectorErrorKind.NotFound)]
    [InlineData("../secrets", ConnectorErrorKind.Invalid)]
    public async Task MissingOrUnsafeKeysFail(string key, ConnectorErrorKind expected)
    {
        Assert.Equal(expected, (await items.GetAsync(key, CancellationToken.None)).Error!.Kind);
    }

    [Fact]
    public async Task SearchFindsItemsByText()
    {
        var hits = (await items.SearchAsync("10+ units", 5, CancellationToken.None)).Value!;

        Assert.Equal("DEMO-1: Bulk discount", Assert.Single(hits).Title);
    }

    [Fact]
    public async Task LocalItemsFormOneSprintWithStatusAssigneeAndBlockers()
    {
        await File.WriteAllTextAsync(Path.Combine(directory, "DEMO-2.md"), "# Discount report\n\n**Type:** Story (CM)\n**Assignee:** Mai\n\nBlocked by: DEMO-1, DEMO-2\n");

        var sprint = Assert.Single((await items.SprintsAsync(CancellationToken.None)).Value!);
        var issues = (await items.IssuesAsync(sprint.Id, CancellationToken.None)).Value!;

        Assert.Equal(["DEMO-1", "DEMO-2"], issues.Select(issue => issue.Reference.Key));
        var report = issues[1];
        Assert.Equal("Story", report.IssueType);
        Assert.Equal("Mai", report.Assignee);
        Assert.Equal(["DEMO-1"], report.BlockedBy);
        Assert.Equal(ConnectorErrorKind.NotFound, (await items.IssuesAsync("42", CancellationToken.None)).Error!.Kind);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
