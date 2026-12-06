using System.Net;
using System.Text.Json;
using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Tests;

namespace TokyoWS.Connectors.GitHub.Tests;

internal sealed class FixedGitHubToken(string? value, GitHubTokenMethod method = GitHubTokenMethod.GhCli) : IGitHubTokenSource
{
    public int Calls { get; private set; }

    public GitHubToken Resolve()
    {
        Calls++;
        return value is null ? GitHubToken.None : new GitHubToken(value, method);
    }
}

internal static class GitHubTestKit
{
    public const string Token = Fixture + "-token";

    private const string Fixture = "gh-test";

    public static GitHubOptions Options(bool enabled = true, string owner = "acme", string repository = "shop", IReadOnlyList<string>? labels = null) => new()
    {
        Enabled = enabled,
        Owner = owner,
        Repository = repository,
        ApiBaseUrl = "https://api.github.test",
        Labels = labels ?? [],
    };

    public static GitHubClient Connect(StubPlatform handler, GitHubOptions? options = null, string? token = Token) =>
        new(options ?? Options(), new FixedGitHubToken(token), new HttpClient(handler));

    public static object Issue(int number, string title, string state = "open", string body = "", string[]? labels = null, string[]? assignees = null, int? milestone = null) => new
    {
        number,
        title,
        state,
        body,
        html_url = $"https://github.test/acme/shop/issues/{number}",
        labels = (labels ?? []).Select(name => new { name }),
        assignees = (assignees ?? []).Select(login => new { login }),
        milestone = milestone is null ? null : new { number = milestone.Value },
    };

    public static object PullRequest(int number, string title) => new
    {
        number,
        title,
        state = "open",
        pull_request = new { url = $"https://api.github.test/repos/acme/shop/pulls/{number}" },
    };

    public static (HttpStatusCode, string) Ok(object body) => (HttpStatusCode.OK, JsonSerializer.Serialize(body));

    public static string Path(HttpRequestMessage request) => request.RequestUri!.PathAndQuery;

    public static bool Is(HttpRequestMessage request, HttpMethod method, string pathPrefix) =>
        request.Method == method && Path(request).StartsWith(pathPrefix, StringComparison.Ordinal);
}
