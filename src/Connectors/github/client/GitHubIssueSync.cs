using System.Text.Json;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Mapping;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.WorkItems.Mapping;

namespace TokyoWS.Connectors.GitHub.Client;

internal sealed record LocalIssue(string Key, string Title, string Body, IReadOnlyList<string> BlockedBy, IReadOnlyList<string> Labels);

internal sealed class GitHubIssueSync(GitHubClient client) : IGitHubIssueSync
{
    public async Task<GitHubSyncReport> SyncFromDirectoryAsync(string directory, CancellationToken cancellationToken)
    {
        var notReady = client.CheckReady();
        if (notReady is not null)
        {
            return new GitHubSyncReport([], notReady.Message);
        }

        if (!Directory.Exists(directory))
        {
            return new GitHubSyncReport([], $"The folder '{directory}' does not exist.");
        }

        var local = BlockersFirst(await ReadLocalAsync(directory, cancellationToken));
        var issues = await client.ListIssuesAsync(cancellationToken);
        if (!issues.IsSuccess)
        {
            return new GitHubSyncReport([], issues.Error!.Message);
        }

        var known = issues.Value!.Select(GitHubMapping.Identify)
            .Where(identity => identity.Keyed)
            .GroupBy(identity => identity.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var labelErrors = await EnsureLabelsAsync(local.Where(item => !known.ContainsKey(item.Key)).SelectMany(item => item.Labels), cancellationToken);

        var entries = new List<GitHubSyncEntry>();
        foreach (var item in local)
        {
            entries.Add(await SyncAsync(item, known, labelErrors, cancellationToken));
        }

        return new GitHubSyncReport(entries, null);
    }

    public async Task<GitHubConnectionReport> CheckAsync(int expectedIssues, CancellationToken cancellationToken)
    {
        var token = client.Tokens.Resolve();
        var configuration = client.ConfigurationError();
        var steps = new List<GitHubCheckStep>
        {
            configuration is null ? Passed("configuration", $"Configured for {client.Name}.") : Failed("configuration", configuration.Message),
            token.IsPresent ? Passed("token", TokenMessage(token.Method)) : Failed("token", client.MissingTokenMessage()),
        };

        var repository = steps.TrueForAll(step => step.Status == GitHubCheckStatus.Passed) ? await client.GetAsync(client.Repository, cancellationToken) : null;
        steps.Add(RepositoryStep(repository));
        steps.Add(WriteStep(repository));

        var issues = repository is { IsSuccess: true } ? await client.ListIssuesAsync(cancellationToken) : null;
        var found = issues is { IsSuccess: true } ? issues.Value!.Count(issue => GitHubMapping.Identify(issue).Keyed) : (int?)null;
        steps.Add(IssuesStep(issues, found, expectedIssues));

        return new GitHubConnectionReport(steps.TrueForAll(step => step.Status == GitHubCheckStatus.Passed), token.Method, found, expectedIssues, steps);
    }

    private async Task<GitHubSyncEntry> SyncAsync(LocalIssue item, Dictionary<string, GitHubIdentity> known, IReadOnlyDictionary<string, string> labelErrors, CancellationToken cancellationToken)
    {
        if (!GitHubMapping.IsKey(item.Key))
        {
            return new GitHubSyncEntry(item.Key, GitHubSyncOutcome.Failed, null, null, $"'{item.Key}' is not an issue key like ABC-1, so it could not be linked by title on later syncs.");
        }

        if (known.TryGetValue(item.Key, out var existing))
        {
            return new GitHubSyncEntry(item.Key, GitHubSyncOutcome.Linked, existing.Number, existing.Url, $"Already on GitHub as #{existing.Number}.");
        }

        var missingLabel = item.Labels.FirstOrDefault(labelErrors.ContainsKey);
        if (missingLabel is not null)
        {
            return new GitHubSyncEntry(item.Key, GitHubSyncOutcome.Failed, null, null, $"Label '{missingLabel}' could not be created: {labelErrors[missingLabel]}");
        }

        var created = await client.PostAsync(
            $"{client.Repository}/issues",
            new { title = $"{item.Key}: {item.Title}", body = Body(item, known), labels = item.Labels },
            cancellationToken);
        if (!created.IsSuccess)
        {
            return new GitHubSyncEntry(item.Key, GitHubSyncOutcome.Failed, null, null, created.Error!.Message);
        }

        var identity = GitHubMapping.Identify(created.Value) with { Key = item.Key, Keyed = true };
        known[item.Key] = identity;
        return new GitHubSyncEntry(item.Key, GitHubSyncOutcome.Created, identity.Number, identity.Url, $"Created #{identity.Number}.");
    }

    private async Task<IReadOnlyDictionary<string, string>> EnsureLabelsAsync(IEnumerable<string> labels, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var label in labels.Distinct(StringComparer.Ordinal))
        {
            var response = await client.PostAsync($"{client.Repository}/labels", new { name = label }, cancellationToken);
            if (!response.IsSuccess && !IsAlreadyExists(response.Error!))
            {
                errors[label] = response.Error!.Message;
            }
        }

        return errors;
    }

    private static async Task<IReadOnlyList<LocalIssue>> ReadLocalAsync(string directory, CancellationToken cancellationToken)
    {
        var items = new List<LocalIssue>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.md").Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileNameWithoutExtension(path);
            var markdown = await File.ReadAllTextAsync(path, cancellationToken);
            var item = LocalWorkItemMapping.Parse(key, markdown, path);
            var fields = LocalWorkItemMapping.Fields(markdown);
            var (prefix, title) = GitHubMapping.SplitTitle(item.Title);
            string[] labels =
            [
                .. fields.TryGetValue("Type", out var type) ? [GitHubMapping.LabelName(GitHubMapping.TypePrefix, type)] : Array.Empty<string>(),
                .. fields.TryGetValue("Status", out var status) ? [GitHubMapping.LabelName(GitHubMapping.StatusPrefix, status)] : Array.Empty<string>(),
            ];
            items.Add(new LocalIssue(key, prefix == key ? title : item.Title, item.Description, LocalWorkItemMapping.BlockedBy(key, markdown), labels));
        }

        return items;
    }

    private static List<LocalIssue> BlockersFirst(IReadOnlyList<LocalIssue> items)
    {
        var byKey = items.GroupBy(item => item.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<LocalIssue>();
        foreach (var item in items)
        {
            Visit(item, byKey, visited, ordered);
        }

        return ordered;
    }

    private static void Visit(LocalIssue item, Dictionary<string, LocalIssue> byKey, HashSet<string> visited, List<LocalIssue> ordered)
    {
        if (!visited.Add(item.Key))
        {
            return;
        }

        foreach (var blocker in item.BlockedBy)
        {
            if (byKey.TryGetValue(blocker, out var blocking))
            {
                Visit(blocking, byKey, visited, ordered);
            }
        }

        ordered.Add(item);
    }

    private static string Body(LocalIssue item, Dictionary<string, GitHubIdentity> known)
    {
        if (item.BlockedBy.Count == 0)
        {
            return item.Body;
        }

        var references = item.BlockedBy.Select(key => known.TryGetValue(key, out var blocker) ? $"#{blocker.Number} ({key})" : key);
        return GitHubMapping.ReplaceBlockedBy(item.Body, $"**Blocked by:** {string.Join(", ", references)}");
    }

    private static bool IsAlreadyExists(ConnectorError error) =>
        error.Kind == ConnectorErrorKind.Invalid && error.Message.Contains("already_exists", StringComparison.Ordinal);

    private static string TokenMessage(GitHubTokenMethod method) => method == GitHubTokenMethod.GhCli
        ? "A token is available from the GitHub CLI (gh auth token)."
        : "A token is available from the configured environment variable.";

    private GitHubCheckStep RepositoryStep(ConnectorResult<JsonElement>? repository) => repository switch
    {
        null => Skipped("repository", "Not checked until configuration and token pass."),
        { IsSuccess: true } => Passed("repository", $"{client.Name} is reachable."),
        _ => Failed("repository", $"{client.Name} is not reachable: {repository.Error!.Message}"),
    };

    private static GitHubCheckStep WriteStep(ConnectorResult<JsonElement>? repository)
    {
        if (repository is not { IsSuccess: true })
        {
            return Skipped("write", "Not checked until the repository is reachable.");
        }

        string[] roles = ["push", "triage", "maintain", "admin"];
        var granted = roles.Where(role => GitHubMapping.HasPermission(repository.Value, role)).ToList();
        return granted.Count > 0
            ? Passed("write", $"The token may write issues ({string.Join(", ", granted)}).")
            : Failed("write", "The token can read the repository but has no push, triage, maintain or admin permission.");
    }

    private static GitHubCheckStep IssuesStep(ConnectorResult<IReadOnlyList<JsonElement>>? issues, int? found, int expected) => (issues, found) switch
    {
        (null, _) => Skipped("issues", "Not checked until the repository is reachable."),
        (_, null) => Failed("issues", $"Issues could not be listed: {issues.Error!.Message}"),
        _ when found >= expected => Passed("issues", $"{found} keyed issues found; {expected} expected."),
        _ => Failed("issues", $"Only {found} of {expected} expected keyed issues exist; run the sync."),
    };

    private static GitHubCheckStep Passed(string name, string message) => new(name, GitHubCheckStatus.Passed, message);

    private static GitHubCheckStep Failed(string name, string message) => new(name, GitHubCheckStatus.Failed, message);

    private static GitHubCheckStep Skipped(string name, string message) => new(name, GitHubCheckStatus.Skipped, message);
}
