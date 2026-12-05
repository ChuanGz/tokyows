using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Jira.Mapping;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Jira.Client;

internal sealed class JiraConnector(PlatformClient client) : IWorkItemSource, IKnowledgeSource, ISprintSource
{
    public const string Read = "read";

    public string Source => "jira";

    public async Task<ConnectorResult<WorkItem>> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (!JiraMapping.IsIssueKey(key))
        {
            return ConnectorResult.Fail<WorkItem>(Source, ConnectorErrorKind.Invalid, $"'{key}' is not a Jira issue key.");
        }

        var response = await client.GetAsync(Read, $"rest/api/2/issue/{Uri.EscapeDataString(key)}?fields=summary,description,status,issuetype,priority,labels,comment,assignee,reporter", cancellationToken);
        return response.IsSuccess
            ? ConnectorResult.Ok<WorkItem>(JiraMapping.ToWorkItem(response.Value, client.Options.BaseUrl))
            : ConnectorResult.Fail<WorkItem>(response.Error!);
    }

    public async Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var jql = $"text ~ \"{JiraMapping.EscapeJql(query)}\" ORDER BY updated DESC";
        var response = await client.GetAsync(Read, $"rest/api/2/search?jql={Uri.EscapeDataString(jql)}&maxResults={limit}&fields=summary,updated,description", cancellationToken);
        if (!response.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<KnowledgeHit>>(response.Error!);
        }

        IReadOnlyList<KnowledgeHit> hits = Json.Array(response.Value, "issues")
            .Select(issue => JiraMapping.ToHit(issue, client.Options.BaseUrl))
            .ToList();
        return ConnectorResult.Ok<IReadOnlyList<KnowledgeHit>>(hits);
    }

    public async Task<ConnectorResult<IReadOnlyList<Sprint>>> SprintsAsync(CancellationToken cancellationToken)
    {
        var boards = await client.GetAsync(Read, "rest/agile/1.0/board?type=scrum&maxResults=20", cancellationToken);
        if (!boards.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<Sprint>>(boards.Error!);
        }

        var sprints = new List<Sprint>();
        foreach (var board in Json.Array(boards.Value, "values"))
        {
            var response = await client.GetAsync(Read, $"rest/agile/1.0/board/{Json.Text(board, "id")}/sprint?state=active,future&maxResults=20", cancellationToken);
            if (!response.IsSuccess)
            {
                return ConnectorResult.Fail<IReadOnlyList<Sprint>>(response.Error!);
            }

            sprints.AddRange(Json.Array(response.Value, "values").Select(sprint => new Sprint(
                Source, Json.Text(sprint, "id"), Json.Text(sprint, "name"), Json.Text(sprint, "state"), Json.Date(sprint, "startDate"), Json.Date(sprint, "endDate"))));
        }

        IReadOnlyList<Sprint> distinct = sprints.DistinctBy(sprint => sprint.Id).ToList();
        return ConnectorResult.Ok<IReadOnlyList<Sprint>>(distinct);
    }

    public async Task<ConnectorResult<IReadOnlyList<SprintIssue>>> IssuesAsync(string sprintId, CancellationToken cancellationToken)
    {
        if (!long.TryParse(sprintId, out _))
        {
            return ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(Source, ConnectorErrorKind.Invalid, $"'{sprintId}' is not a Jira sprint ID.");
        }

        var response = await client.GetAsync(Read, $"rest/agile/1.0/sprint/{sprintId}/issue?maxResults=200&fields=summary,status,assignee,issuetype,issuelinks", cancellationToken);
        if (!response.IsSuccess)
        {
            return ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(response.Error!);
        }

        IReadOnlyList<SprintIssue> issues = Json.Array(response.Value, "issues").Select(issue => new SprintIssue(
            new WorkReference(Source, Json.Text(issue, "key")),
            Json.Text(issue, "fields", "summary"),
            NullIfEmpty(Json.Text(issue, "fields", "status", "name")),
            NullIfEmpty(Json.Text(issue, "fields", "assignee", "displayName")),
            NullIfEmpty(Json.Text(issue, "fields", "issuetype", "name")),
            Json.Array(issue, "fields", "issuelinks")
                .Where(link => Json.Text(link, "type", "inward").Contains("blocked by", StringComparison.OrdinalIgnoreCase))
                .Select(link => Json.Text(link, "inwardIssue", "key"))
                .Where(key => key.Length > 0)
                .ToList())).ToList();
        return ConnectorResult.Ok<IReadOnlyList<SprintIssue>>(issues);
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
