namespace TokyoWS.Connectors.Host;

public enum GitHubTokenMethod
{
    None,
    Environment,
    GhCli,
}

public enum GitHubSyncOutcome
{
    Created,
    Linked,
    Failed,
}

public sealed record GitHubSyncEntry(string Key, GitHubSyncOutcome Outcome, int? Number, string? Url, string Message);

public sealed record GitHubSyncReport(IReadOnlyList<GitHubSyncEntry> Items, string? Error)
{
    public int Created => Items.Count(item => item.Outcome == GitHubSyncOutcome.Created);

    public int Linked => Items.Count(item => item.Outcome == GitHubSyncOutcome.Linked);

    public int Failed => Items.Count(item => item.Outcome == GitHubSyncOutcome.Failed);
}

public enum GitHubCheckStatus
{
    Passed,
    Failed,
    Skipped,
}

public sealed record GitHubCheckStep(string Name, GitHubCheckStatus Status, string Message);

public sealed record GitHubConnectionReport(bool Connected, GitHubTokenMethod TokenMethod, int? IssuesFound, int ExpectedIssues, IReadOnlyList<GitHubCheckStep> Steps);

public interface IGitHubIssueSync
{
    Task<GitHubSyncReport> SyncFromDirectoryAsync(string directory, CancellationToken cancellationToken);

    Task<GitHubConnectionReport> CheckAsync(int expectedIssues, CancellationToken cancellationToken);
}
