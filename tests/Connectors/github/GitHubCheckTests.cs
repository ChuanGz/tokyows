using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Tests;
using static TokyoWS.Connectors.GitHub.Tests.GitHubTestKit;

namespace TokyoWS.Connectors.GitHub.Tests;

public sealed class GitHubCheckTests
{
    private static readonly object[] Issues = [Issue(1, "ECOM-01: Login"), Issue(2, "ECOM-02: Cart"), Issue(3, "Unkeyed"), PullRequest(4, "ECOM-03: Not an issue")];

    [Fact]
    public async Task EveryStepPassingMeansConnected()
    {
        var report = await Check(Repository(push: true), expected: 2);

        Assert.True(report.Connected);
        Assert.Equal(GitHubTokenMethod.GhCli, report.TokenMethod);
        Assert.Equal(2, report.IssuesFound);
        Assert.Equal(["configuration", "token", "repository", "write", "issues"], report.Steps.Select(step => step.Name));
        Assert.All(report.Steps, step => Assert.Equal(GitHubCheckStatus.Passed, step.Status));
        Assert.Contains("GitHub CLI", report.Steps[1].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, JsonSerializer.Serialize(report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TriageCountsAsWritePermission()
    {
        var report = await Check(Repository(push: false, triage: true), expected: 2);

        Assert.True(report.Connected);
        Assert.Contains("triage", Step(report, "write").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReadOnlyTokenIsNotConnected()
    {
        var report = await Check(Repository(push: false), expected: 2);

        Assert.False(report.Connected);
        Assert.Equal(GitHubCheckStatus.Failed, Step(report, "write").Status);
        Assert.Equal(GitHubCheckStatus.Passed, Step(report, "issues").Status);
    }

    [Fact]
    public async Task FewerKeyedIssuesThanExpectedIsNotConnected()
    {
        var report = await Check(Repository(push: true), expected: 5);

        Assert.False(report.Connected);
        Assert.Equal(GitHubCheckStatus.Failed, Step(report, "issues").Status);
        Assert.Contains("2 of 5", Step(report, "issues").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutATokenTheRemoteStepsAreSkippedAndNothingIsCalled()
    {
        var platform = new StubPlatform(_ => Ok(Repository(push: true)));

        var report = await new GitHubIssueSync(Connect(platform, token: null)).CheckAsync(2, CancellationToken.None);

        Assert.False(report.Connected);
        Assert.Equal(GitHubTokenMethod.None, report.TokenMethod);
        Assert.Equal(GitHubCheckStatus.Failed, Step(report, "token").Status);
        Assert.Equal([GitHubCheckStatus.Skipped, GitHubCheckStatus.Skipped, GitHubCheckStatus.Skipped], report.Steps.Skip(2).Select(step => step.Status));
        Assert.Null(report.IssuesFound);
        Assert.Empty(platform.Requests);
    }

    [Fact]
    public async Task AnUnreachableRepositoryFailsWithItsReason()
    {
        var platform = new StubPlatform(_ => (HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}"));

        var report = await new GitHubIssueSync(Connect(platform)).CheckAsync(0, CancellationToken.None);

        Assert.False(report.Connected);
        Assert.Contains("HTTP 404", Step(report, "repository").Message, StringComparison.Ordinal);
        Assert.Equal(GitHubCheckStatus.Skipped, Step(report, "write").Status);
    }

    [Fact]
    public async Task TheProbeListsGitHubWithResolverTokenPresenceAndRedactsTheToken()
    {
        var root = System.IO.Path.GetTempPath();
        var options = new ConnectorsOptions { RootDirectory = root, WorkspacesDirectory = root, GitHub = Options() };
        var probe = new ConnectionProbe(options, new StubFactory(new StubPlatform(_ => Ok(Repository(push: true)))), TimeProvider.System, new FixedGitHubToken(Token));

        var github = Assert.Single(probe.Describe(), connection => connection.Name == "github");
        var result = await probe.ProbeAsync("github", CancellationToken.None);

        Assert.True(github.TokenPresent);
        Assert.Null(github.TokenEnv);
        Assert.Equal("https://api.github.test/repos/acme/shop", github.Location);
        Assert.Equal(ProbeStatus.Ok, result.Status);
        Assert.Equal("auth [redacted]", probe.Redact($"auth {Token}"));
    }

    [Fact]
    public async Task ADisabledGitHubIsNotProbedOrAskedForAToken()
    {
        var root = System.IO.Path.GetTempPath();
        var tokens = new FixedGitHubToken(Token);
        var platform = new StubPlatform(_ => Ok(Repository(push: true)));
        var probe = new ConnectionProbe(new ConnectorsOptions { RootDirectory = root, WorkspacesDirectory = root, GitHub = Options(enabled: false) }, new StubFactory(platform), TimeProvider.System, tokens);

        Assert.False(Assert.Single(probe.Describe(), connection => connection.Name == "github").TokenPresent);
        Assert.Equal(ProbeStatus.Disabled, (await probe.ProbeAsync("github", CancellationToken.None)).Status);
        Assert.Equal(0, tokens.Calls);
        Assert.Empty(platform.Requests);
    }

    [Fact]
    public void TheConnectorsRegisterGitHubAsSourcesAndTheIssueSync()
    {
        var root = System.IO.Path.GetTempPath();
        using var provider = new ServiceCollection()
            .AddSingleton<IGitHubTokenSource>(new FixedGitHubToken(null))
            .AddTokyoConnectors(new ConnectorsOptions { RootDirectory = root, WorkspacesDirectory = root })
            .BuildServiceProvider();

        Assert.Contains(provider.GetServices<IWorkItemSource>(), source => source.Source == "github");
        Assert.Contains(provider.GetServices<ISprintSource>(), source => source.Source == "github");
        Assert.IsType<GitHubIssueSync>(provider.GetRequiredService<IGitHubIssueSync>());
    }

    private static async Task<GitHubConnectionReport> Check(object repository, int expected)
    {
        var platform = new StubPlatform(request => Path(request).StartsWith("/repos/acme/shop/issues", StringComparison.Ordinal) ? Ok(Issues) : Ok(repository));
        return await new GitHubIssueSync(Connect(platform)).CheckAsync(expected, CancellationToken.None);
    }

    private static object Repository(bool push, bool triage = false) => new
    {
        full_name = "acme/shop",
        permissions = new { admin = false, maintain = false, push, triage, pull = true },
    };

    private static GitHubCheckStep Step(GitHubConnectionReport report, string name) => Assert.Single(report.Steps, step => step.Name == name);

    private sealed class StubFactory(StubPlatform platform) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(platform);
    }
}
