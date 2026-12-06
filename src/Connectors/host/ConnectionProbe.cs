using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Client;

namespace TokyoWS.Connectors.Host;

internal sealed class ConnectionProbe(ConnectorsOptions options, IHttpClientFactory http, TimeProvider clock, IGitHubTokenSource gitHubTokens) : IConnectionProbe
{
    private const string Redacted = "[redacted]";
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
    private readonly GitHubProbe gitHub = new(options.GitHub, gitHubTokens);

    public IReadOnlyList<ConnectionInfo> Describe() =>
        [
            .. options.Repositories.Select(repository => new ConnectionInfo(
                repository.Key, ConnectionKind.Repository, true, repository.LocalPath, repository.Members, null, false, ["read"])),
            .. Platforms().Select(pair => new ConnectionInfo(
                pair.Name,
                ConnectionKind.Platform,
                pair.Options.Enabled,
                pair.Options.BaseUrl,
                [],
                string.IsNullOrWhiteSpace(pair.Options.TokenEnv) ? null : pair.Options.TokenEnv,
                TokenOf(pair.Options) is not null,
                pair.Options.PermittedOperations)),
            gitHub.Describe(),
        ];

    public async Task<ProbeResult> ProbeAsync(string name, CancellationToken cancellationToken)
    {
        var repository = options.Repositories.FirstOrDefault(item => string.Equals(item.Key, name, StringComparison.OrdinalIgnoreCase));
        if (repository is not null)
        {
            return Result(repository.Key, ProbeRepository(repository));
        }

        if (string.Equals(name, GitHubClient.Connector, StringComparison.OrdinalIgnoreCase))
        {
            return Result(GitHubClient.Connector, await ProbeGitHubAsync(cancellationToken));
        }

        var platform = Platforms().FirstOrDefault(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase));
        if (platform.Options is null)
        {
            return Result(name, (ProbeStatus.Misconfigured, $"No repository or platform is named '{name}'."));
        }

        return Result(platform.Name, await ProbePlatformAsync(platform.Options, cancellationToken));
    }

    public bool ContainsSecret(string text) => Tokens().Any(token => text.Contains(token, StringComparison.Ordinal));

    public string Redact(string text) => Tokens().Aggregate(text, (current, token) => current.Replace(token, Redacted, StringComparison.Ordinal));

    internal static (ProbeStatus Status, string Detail) ProbeRepository(RepositoryOptions repository)
    {
        if (!Directory.Exists(repository.LocalPath))
        {
            return (ProbeStatus.Misconfigured, $"The folder '{repository.LocalPath}' does not exist.");
        }

        var missing = repository.Members.Where(member => !Directory.Exists(Path.Combine(repository.LocalPath, member))).ToList();
        if (missing.Count > 0)
        {
            return (ProbeStatus.Misconfigured, $"Missing member folders: {string.Join(", ", missing)}.");
        }

        if (repository.Members.Count > 0)
        {
            var kinds = repository.Members.Select(member => $"{member} ({(IsGit(Path.Combine(repository.LocalPath, member)) ? "git" : "folder")})");
            return (ProbeStatus.Ok, $"{repository.Members.Count} repositories in one working copy: {string.Join(", ", kinds)}.");
        }

        return (ProbeStatus.Ok, IsGit(repository.LocalPath) ? "Git checkout; runs clone its committed HEAD." : "Plain folder; runs copy it and commit a base.");
    }

    private async Task<(ProbeStatus, string)> ProbePlatformAsync(PlatformOptions platform, CancellationToken cancellationToken)
    {
        if (!platform.Enabled)
        {
            return (ProbeStatus.Disabled, "Turned off in config/tokyows.json; not contacted.");
        }

        if (!Uri.TryCreate(platform.BaseUrl, UriKind.Absolute, out var baseUrl))
        {
            return (ProbeStatus.Misconfigured, "No valid base URL is configured.");
        }

        if (TokenOf(platform) is null)
        {
            return (ProbeStatus.Misconfigured, $"The environment variable '{platform.TokenEnv}' holds no token.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            using var response = await http.CreateClient("tokyows-connectors").GetAsync(baseUrl, timeout.Token);
            return (ProbeStatus.Ok, $"{baseUrl.Host} answered HTTP {(int)response.StatusCode}. The token is set; it is checked on first use.");
        }
        catch (HttpRequestException exception)
        {
            return (ProbeStatus.Unreachable, exception.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (ProbeStatus.Unreachable, $"{baseUrl.Host} did not answer within {ProbeTimeout.TotalSeconds:0} seconds.");
        }
    }

    private async Task<(ProbeStatus, string)> ProbeGitHubAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            return await gitHub.ProbeAsync(http.CreateClient("tokyows-connectors"), timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (ProbeStatus.Unreachable, $"GitHub did not answer within {ProbeTimeout.TotalSeconds:0} seconds.");
        }
    }

    private ProbeResult Result(string name, (ProbeStatus Status, string Detail) outcome) =>
        new(name, outcome.Status, Redact(outcome.Detail), clock.GetUtcNow());

    private IEnumerable<(string Name, PlatformOptions Options)> Platforms() =>
        [("jira", options.Jira), ("confluence", options.Confluence), ("bitbucket", options.Bitbucket), ("webex", options.Webex)];

    private IEnumerable<string> Tokens() =>
        Platforms().Select(pair => TokenOf(pair.Options)).Append(gitHub.Token()).OfType<string>().Where(token => token.Length >= 4).Distinct();

    private static string? TokenOf(PlatformOptions platform)
    {
        var value = string.IsNullOrWhiteSpace(platform.TokenEnv) ? null : Environment.GetEnvironmentVariable(platform.TokenEnv);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static bool IsGit(string path) => Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git"));
}
