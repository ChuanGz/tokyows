namespace TokyoWS.Connectors.Contract;

public sealed record RepositoryInfo(string Project, string Slug, string Name, string? DefaultBranch, string? CloneUrl, string? WebUrl);

public sealed record PullRequestInfo(long Id, string Title, string State, string Author, string FromBranch, string ToBranch, string? WebUrl);

public interface IRepositorySource
{
    Task<ConnectorResult<RepositoryInfo>> GetRepositoryAsync(string project, string slug, CancellationToken cancellationToken);

    Task<ConnectorResult<PullRequestInfo>> GetPullRequestAsync(string project, string slug, long id, CancellationToken cancellationToken);
}
