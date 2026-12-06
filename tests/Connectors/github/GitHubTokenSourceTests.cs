using TokyoWS.Connectors.GitHub.Client;
using TokyoWS.Connectors.Host;

namespace TokyoWS.Connectors.GitHub.Tests;

public sealed class GitHubTokenSourceTests
{
    private const string Variable = "TOKYOWS_TEST_GH_TOKEN";

    [Fact]
    public void ATokenInTheEnvironmentWinsAndIsTrimmed()
    {
        Environment.SetEnvironmentVariable(Variable, "  secret  ");
        try
        {
            var token = new GitHubTokenSource(new GitHubOptions { TokenEnv = Variable, UseGhCli = false }).Resolve();

            Assert.Equal("secret", token.Value);
            Assert.Equal(GitHubTokenMethod.Environment, token.Method);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, null);
        }
    }

    [Fact]
    public void WithNoEnvironmentTokenAndTheCliDisabledThereIsNoToken()
    {
        Environment.SetEnvironmentVariable(Variable, " ");
        try
        {
            var token = new GitHubTokenSource(new GitHubOptions { TokenEnv = Variable, UseGhCli = false }).Resolve();

            Assert.Null(token.Value);
            Assert.Equal(GitHubTokenMethod.None, token.Method);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, null);
        }
    }

    [Fact]
    public void TheCliIsAskedOnlyOnceAndNeverThrows()
    {
        var source = new GitHubTokenSource(new GitHubOptions { TokenEnv = string.Empty, UseGhCli = true });

        var first = source.Resolve();
        var second = source.Resolve();

        Assert.Equal(first.Value, second.Value);
        Assert.Equal(first.Method, second.Method);
    }
}
