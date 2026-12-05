using TokyoWS.Connectors.Bitbucket.Mapping;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Bitbucket.Client;

internal sealed class BitbucketConnector(PlatformClient client) : IRepositorySource
{
    public const string Read = "read";

    public async Task<ConnectorResult<RepositoryInfo>> GetRepositoryAsync(string project, string slug, CancellationToken cancellationToken)
    {
        var path = $"rest/api/1.0/projects/{Uri.EscapeDataString(project)}/repos/{Uri.EscapeDataString(slug)}";
        var repository = await client.GetAsync(Read, path, cancellationToken);
        if (!repository.IsSuccess)
        {
            return ConnectorResult.Fail<RepositoryInfo>(repository.Error!);
        }

        var branch = await client.GetAsync(Read, path + "/default-branch", cancellationToken);
        return ConnectorResult.Ok<RepositoryInfo>(BitbucketMapping.ToRepository(repository.Value, branch.IsSuccess ? branch.Value : null));
    }

    public async Task<ConnectorResult<PullRequestInfo>> GetPullRequestAsync(string project, string slug, long id, CancellationToken cancellationToken)
    {
        var path = $"rest/api/1.0/projects/{Uri.EscapeDataString(project)}/repos/{Uri.EscapeDataString(slug)}/pull-requests/{id}";
        var response = await client.GetAsync(Read, path, cancellationToken);
        return response.IsSuccess
            ? ConnectorResult.Ok<PullRequestInfo>(BitbucketMapping.ToPullRequest(response.Value))
            : ConnectorResult.Fail<PullRequestInfo>(response.Error!);
    }
}
