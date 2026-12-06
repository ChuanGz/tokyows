using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.WorkItems.Mapping;

namespace TokyoWS.Connectors.WorkItems.Client;

internal sealed class LocalWorkItems(ConnectorsOptions options) : IWorkItemSource, IKnowledgeSource, ISprintSource
{
    public const string LocalSprintId = "local";

    public string Source => "local";

    public async Task<ConnectorResult<WorkItem>> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (options.LocalWorkItemsDirectory is null)
        {
            return ConnectorResult.Fail<WorkItem>(Source, ConnectorErrorKind.Invalid, "No local work item directory is configured.");
        }

        if (!LocalWorkItemMapping.IsKey(key))
        {
            return ConnectorResult.Fail<WorkItem>(Source, ConnectorErrorKind.Invalid, $"'{key}' is not a valid local work item key.");
        }

        var path = Path.Combine(options.LocalWorkItemsDirectory, key + ".md");
        if (!File.Exists(path))
        {
            return ConnectorResult.Fail<WorkItem>(Source, ConnectorErrorKind.NotFound, $"Work item '{key}' was not found in {options.LocalWorkItemsDirectory}.");
        }

        return ConnectorResult.Ok<WorkItem>(LocalWorkItemMapping.Parse(key, await File.ReadAllTextAsync(path, cancellationToken), path));
    }

    public async Task<ConnectorResult<IReadOnlyList<KnowledgeHit>>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        if (options.LocalWorkItemsDirectory is null || !Directory.Exists(options.LocalWorkItemsDirectory))
        {
            return ConnectorResult.Ok<IReadOnlyList<KnowledgeHit>>([]);
        }

        var hits = new List<KnowledgeHit>();
        foreach (var path in Directory.EnumerateFiles(options.LocalWorkItemsDirectory, "*.md").Order(StringComparer.Ordinal))
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken);
            var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                continue;
            }

            var item = LocalWorkItemMapping.Parse(Path.GetFileNameWithoutExtension(path), text, path);
            var start = Math.Max(0, index - 80);
            var excerpt = text.Substring(start, Math.Min(240, text.Length - start)).ReplaceLineEndings(" ").Trim();
            hits.Add(new KnowledgeHit(Source, $"{item.Reference.Key}: {item.Title}", excerpt, item.Url, File.GetLastWriteTimeUtc(path)));
            if (hits.Count >= limit)
            {
                break;
            }
        }

        return ConnectorResult.Ok<IReadOnlyList<KnowledgeHit>>(hits);
    }

    public Task<ConnectorResult<IReadOnlyList<Sprint>>> SprintsAsync(CancellationToken cancellationToken) =>
    Task.FromResult(options.LocalWorkItemsDirectory is null || !Directory.Exists(options.LocalWorkItemsDirectory)
        ? ConnectorResult.Ok<IReadOnlyList<Sprint>>([])
        : ConnectorResult.Ok<IReadOnlyList<Sprint>>([new Sprint(Source, LocalSprintId, "Local work items", "active", null, null)]));

    public async Task<ConnectorResult<IReadOnlyList<SprintIssue>>> IssuesAsync(string sprintId, CancellationToken cancellationToken)
    {
        if (sprintId != LocalSprintId || options.LocalWorkItemsDirectory is null || !Directory.Exists(options.LocalWorkItemsDirectory))
        {
            return ConnectorResult.Fail<IReadOnlyList<SprintIssue>>(Source, ConnectorErrorKind.NotFound, $"Sprint '{sprintId}' does not exist.");
        }

        var issues = new List<SprintIssue>();
        foreach (var path in Directory.EnumerateFiles(options.LocalWorkItemsDirectory, "*.md").Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileNameWithoutExtension(path);
            if (!LocalWorkItemMapping.IsKey(key))
            {
                continue;
            }

            var text = await File.ReadAllTextAsync(path, cancellationToken);
            var item = LocalWorkItemMapping.Parse(key, text, path);
            var fields = LocalWorkItemMapping.Fields(text);
            var blockedBy = LocalWorkItemMapping.BlockedBy(key, text);
            issues.Add(new SprintIssue(item.Reference, item.Title, fields.GetValueOrDefault("Status"), fields.GetValueOrDefault("Assignee"), fields.GetValueOrDefault("Type"), blockedBy));
        }

        return ConnectorResult.Ok<IReadOnlyList<SprintIssue>>(issues);
    }
}
