using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.GitHub.Tests;

namespace TokyoWS.Connectors.Host.Tests;

public sealed class ConnectionProbeTests : IDisposable
{
    private const string TokenEnv = "TOKYOWS_PROBE_TEST_TOKEN";
    private static readonly string Token = Guid.NewGuid().ToString("N");
    private readonly string root = Path.Combine(Path.GetTempPath(), "tokyows-probe-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ADisabledPlatformIsNotContactedAndAnEnabledOneWithoutATokenIsMisconfigured()
    {
        var http = new CountingFactory();
        var probe = Probe(http, new PlatformOptions { Enabled = false, BaseUrl = "https://jira.example", TokenEnv = TokenEnv }, new PlatformOptions { Enabled = true, BaseUrl = "https://wiki.example", TokenEnv = "TOKYOWS_PROBE_UNSET" });

        var jira = await probe.ProbeAsync("jira", CancellationToken.None);
        var confluence = await probe.ProbeAsync("confluence", CancellationToken.None);

        Assert.Equal(ProbeStatus.Disabled, jira.Status);
        Assert.Equal(ProbeStatus.Misconfigured, confluence.Status);
        Assert.Contains("TOKYOWS_PROBE_UNSET", confluence.Detail, StringComparison.Ordinal);
        Assert.Equal(0, http.Created);
    }

    [Fact]
    public async Task AMultiRepositoryEntryReportsEachMemberAndAMissingMember()
    {
        Directory.CreateDirectory(Path.Combine(root, "cm", "backend", ".git"));
        Directory.CreateDirectory(Path.Combine(root, "cm", "frontend"));
        var probe = Probe(new CountingFactory(), new PlatformOptions(), new PlatformOptions(), [
            new RepositoryOptions { Key = "cm", LocalPath = Path.Combine(root, "cm"), Members = ["backend", "frontend"] },
            new RepositoryOptions { Key = "broken", LocalPath = Path.Combine(root, "cm"), Members = ["backend", "mobile"] },
        ]);

        var cm = await probe.ProbeAsync("cm", CancellationToken.None);
        var broken = await probe.ProbeAsync("broken", CancellationToken.None);

        Assert.Equal(ProbeStatus.Ok, cm.Status);
        Assert.Contains("backend (git)", cm.Detail, StringComparison.Ordinal);
        Assert.Contains("frontend (folder)", cm.Detail, StringComparison.Ordinal);
        Assert.Equal(ProbeStatus.Misconfigured, broken.Status);
        Assert.Contains("mobile", broken.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TokenValuesAreDescribedOnlyByPresenceAndAreRedacted()
    {
        Environment.SetEnvironmentVariable(TokenEnv, Token);
        try
        {
            var probe = Probe(new CountingFactory(), new PlatformOptions { Enabled = true, BaseUrl = "https://jira.example", TokenEnv = TokenEnv }, new PlatformOptions());

            var jira = Assert.Single(probe.Describe(), connection => connection.Name == "jira");
            Assert.True(jira.TokenPresent);
            Assert.DoesNotContain(Token, System.Text.Json.JsonSerializer.Serialize(probe.Describe()), StringComparison.Ordinal);
            Assert.True(probe.ContainsSecret($"rule note {Token}"));
            Assert.Equal("auth [redacted] here", probe.Redact($"auth {Token} here"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TokenEnv, null);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private ConnectionProbe Probe(CountingFactory http, PlatformOptions jira, PlatformOptions confluence, IReadOnlyList<RepositoryOptions>? repositories = null) =>
        new(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "workspaces"),
            Repositories = repositories ?? [],
            Jira = jira,
            Confluence = confluence,
        }, http, TimeProvider.System, new FixedGitHubToken(null));

    private sealed class CountingFactory : IHttpClientFactory
    {
        public int Created { get; private set; }

        public HttpClient CreateClient(string name)
        {
            Created++;
            return new HttpClient();
        }
    }
}
