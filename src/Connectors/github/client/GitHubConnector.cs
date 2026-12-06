using System.Globalization;
using System.Text.Json;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Mapping;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.GitHub.Client;

internal sealed class GitHubConnector(GitHubClient client) : IWorkItemSource, ISprintSource
{
    public const string OpenSprintId = "open";
    public const string MilestonePrefix = "milestone-";

    public string Source => GitHubClient.Connector;

    public async Task<ConnectorResult<WorkItem>> GetAsync(string key, CancellationToken cancellationToken)
    {
        var notReady = client.CheckReady();
        if (notReady is not null)
        {
            return ConnectorResult.Fail<WorkItem>(notReady);
        }

        var issue = await FindAsync(key, cancellationToken);
        if (!issue.IsSuccess)
        {
            return ConnectorResult.Fail<WorkItem>(issue.Error!);
        }

        var comments = await client.GetAllAsync($"{client.Repository}/issues/{GitHubMapping.Number(issue.Value)}/comments", cancellationToken);
        return comments.IsSuccess
            ? ConnectorResult.Ok(GitHubMapping.ToWorkItem(issue.Value, comments.Value!))
            : ConnectorResult.Fail<WorkItem>(comments.Error!);
    }

    public async Task<ConnectorResult<IReadOnlyList<Sprint>>> SprintsAsync(CancellationToken cancellationToken)
    {
        var milestones = await client.GetAllAsync($"{client.Repository}/milestones?state=open", cancellationToken);
        if (!milestones.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<Sprint>>(milestones.Error!);
        }

        IReadOnlyList<Sprint> sprints =
        [
            new Sprint(Source, OpenSprintId, "Open GitHub issues", "active", null, null),
            .. milestones.Value!.Select(milestone => new Sprint(
                Source, MilestonePrefix + GitHubMapping.Number(milestone).ToString(CultureInfo.InvariantCulture), Json.Text(milestone, "title"), "active", null, Json.Date(milestone, "due_on"))),
        ];
        return ConnectorResult.Ok(sprints);
    }

    public async Task<ConnectorResult<IReadOnlyList<SprintIssue>>> IssuesAsync(string sprintId, CancellationToken cancellationToken)
    {
        var inSprint = SprintFilter(sprintId);
        if (inSprint is null)
        {
            return ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(Source, ConnectorErrorKind.NotFound, $"Sprint '{sprintId}' does not exist. Use '{OpenSprintId}' or '{MilestonePrefix}<number>'.");
        }

        var issues = await client.ListIssuesAsync(cancellationToken);
        if (!issues.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(issues.Error!);
        }

        var keys = GitHubMapping.KeysByNumber(issues.Value!);
        IReadOnlyList<SprintIssue> selected = issues.Value!
            .Where(inSprint)
            .Where(HasRequiredLabels)
            .Select(issue => GitHubMapping.ToSprintIssue(issue, keys))
            .ToList();
        return ConnectorResult.Ok(selected);
    }

    private async Task<ConnectorResult<JsonElement>> FindAsync(string key, CancellationToken cancellationToken)
    {
        if (GitHubMapping.TryParseNumber(key, out var number))
        {
            var issue = await client.GetAsync($"{client.Repository}/issues/{number}", cancellationToken);
            return issue.IsSuccess && GitHubMapping.IsPullRequest(issue.Value)
                ? ConnectorResult.Fail<JsonElement>(Source, ConnectorErrorKind.NotFound, $"#{number} is a pull request, not an issue.")
                : issue;
        }

        if (!GitHubMapping.IsKey(key))
        {
            return ConnectorResult.Fail<JsonElement>(Source, ConnectorErrorKind.Invalid, $"'{key}' is not a GitHub issue key, number or #number.");
        }

        var issues = await client.ListIssuesAsync(cancellationToken);
        if (!issues.IsSuccess)
        {
            return ConnectorResult.Fail<JsonElement>(issues.Error!);
        }

        var matches = issues.Value!.Where(candidate => GitHubMapping.Identify(candidate).Key == key).Take(1).ToList();
        return matches.Count == 1
            ? ConnectorResult.Ok(matches[0])
            : ConnectorResult.Fail<JsonElement>(Source, ConnectorErrorKind.NotFound, $"No issue in {client.Name} has a title starting with '{key}'.");
    }

    private static Func<JsonElement, bool>? SprintFilter(string sprintId)
    {
        if (sprintId == OpenSprintId)
        {
            return issue => Json.Text(issue, "state") == "open";
        }

        return sprintId.StartsWith(MilestonePrefix, StringComparison.Ordinal)
            && int.TryParse(sprintId[MilestonePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var milestone)
            ? issue => issue.TryGetProperty("milestone", out var value) && GitHubMapping.Number(value) == milestone
            : null;
    }

    private bool HasRequiredLabels(JsonElement issue)
    {
        var labels = GitHubMapping.Labels(issue);
        return client.Options.Labels.All(required => labels.Contains(required, StringComparer.OrdinalIgnoreCase));
    }
}
