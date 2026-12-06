using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;

namespace TokyoWS.Connectors.GitHub.Client;

internal sealed class GitHubProbe(GitHubOptions options, IGitHubTokenSource tokens)
{
    private static readonly IReadOnlyList<string> Operations = ["read", "create-issue"];

    public ConnectionInfo Describe() => new(
        GitHubClient.Connector,
        ConnectionKind.Platform,
        options.Enabled,
        string.IsNullOrWhiteSpace(options.Owner) || string.IsNullOrWhiteSpace(options.Repository)
            ? options.ApiBaseUrl
            : $"{options.ApiBaseUrl.TrimEnd('/')}/repos/{options.Owner.Trim()}/{options.Repository.Trim()}",
        [],
        string.IsNullOrWhiteSpace(options.TokenEnv) ? null : options.TokenEnv,
        Token() is not null,
        Operations);

    public string? Token() => options.Enabled ? tokens.Resolve().Value : null;

    public async Task<(ProbeStatus Status, string Detail)> ProbeAsync(HttpClient http, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return (ProbeStatus.Disabled, "Turned off in config/tokyows.json; not contacted.");
        }

        var client = new GitHubClient(options, tokens, http);
        var notReady = client.CheckReady();
        if (notReady is not null)
        {
            return (ProbeStatus.Misconfigured, notReady.Message);
        }

        var repository = await client.GetAsync(client.Repository, cancellationToken);
        if (repository.IsSuccess)
        {
            return (ProbeStatus.Ok, $"{client.Name} is reachable; the token comes from {(tokens.Resolve().Method == GitHubTokenMethod.GhCli ? "the GitHub CLI" : "the environment")}.");
        }

        return repository.Error!.Kind is ConnectorErrorKind.Unavailable
            ? (ProbeStatus.Unreachable, repository.Error.Message)
            : (ProbeStatus.Misconfigured, $"{client.Name}: {repository.Error.Message}");
    }
}
