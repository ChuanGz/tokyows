using TokyoWS.Runtime.Host;
using TokyoWS.Runtime.Kernel;
using TokyoWS.Runtime.Modules.Sandbox.Contract;
using SandboxRules = TokyoWS.Runtime.Modules.Sandbox.Domain.Sandbox;

namespace TokyoWS.Runtime.Modules.Sandbox.Tests;

public sealed class SandboxRuleTests
{
    [Fact]
    public async Task AnAllowedCommandRunsInTheConfiguredCheckoutOnly()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var service = root.CreateSubdirectory("orders").FullName;
            var data = Path.Combine(root.FullName, "data");
            var sandbox = new SandboxRules(new RuntimeOptions
            {
                RootDirectory = root.FullName,
                TeamFile = "",
                SkillsDirectory = "",
                ScratchDirectory = data,
                SandboxRoot = data,
                DirectCheckoutPaths = [service],
            }, new ProcessRunner());
            var command = new CommandSpec("dotnet", ["--version"], service, ["dotnet --version"]);
            Assert.True((await sandbox.RunAsync(command, CancellationToken.None)).Succeeded);
            Assert.False((await sandbox.RunAsync(command with { WorkingDirectory = service + "-other" }, CancellationToken.None)).Allowed);
            Assert.False((await sandbox.RunAsync(command with { AllowedCommands = [] }, CancellationToken.None)).Allowed);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("dotnet test", true)]
    [InlineData("dotnet test --no-build", true)]
    [InlineData("dotnet testx", false)]
    [InlineData("dotnet", false)]
    [InlineData("git push", false)]
    public void ACommandRunsOnlyWhenItStartsWithAnAllowedCommand(string commandLine, bool allowed)
    {
        Assert.Equal(allowed, SandboxRules.IsAllowed(commandLine, ["dotnet test", "dotnet build"]));
    }

    [Theory]
    [InlineData("TOKYOWS_JIRA_TOKEN", true)]
    [InlineData("GITHUB_TOKEN", true)]
    [InlineData("DB_PASSWORD", true)]
    [InlineData("AWS_SECRET_ACCESS_KEY", true)]
    [InlineData("PATH", false)]
    [InlineData("DOTNET_ROOT", false)]
    public void CredentialsAreRecognisedByName(string name, bool secret)
    {
        Assert.Equal(secret, SandboxRules.IsSecretName(name));
    }
}
