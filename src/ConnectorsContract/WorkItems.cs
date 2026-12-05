namespace TokyoWS.Connectors.Contract;

public sealed record WorkReference(string Source, string Key)
{
    public override string ToString() => $"{Source}:{Key}";
}

public sealed record WorkItemComment(string Author, DateTimeOffset? Created, string Body);

public sealed record WorkItem(
    WorkReference Reference,
    string Title,
    string Description,
    string? Url,
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlyList<WorkItemComment> Comments);

public interface IWorkItemSource
{
    string Source { get; }

    Task<ConnectorResult<WorkItem>> GetAsync(string key, CancellationToken cancellationToken);
}

public sealed record Sprint(string Source, string Id, string Name, string State, DateTimeOffset? Start, DateTimeOffset? End);

public sealed record SprintIssue(WorkReference Reference, string Title, string? Status, string? Assignee, string? IssueType, IReadOnlyList<string> BlockedBy);

public interface ISprintSource
{
    string Source { get; }

    Task<ConnectorResult<IReadOnlyList<Sprint>>> SprintsAsync(CancellationToken cancellationToken);

    Task<ConnectorResult<IReadOnlyList<SprintIssue>>> IssuesAsync(string sprintId, CancellationToken cancellationToken);
}
