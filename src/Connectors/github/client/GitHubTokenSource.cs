using System.Diagnostics;
using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.GitHub.Client;

internal sealed class GitHubToken(string? value, GitHubTokenMethod method)
{
    public static GitHubToken None { get; } = new(null, GitHubTokenMethod.None);

    public string? Value { get; } = value;

    public GitHubTokenMethod Method { get; } = method;

    public bool IsPresent => !string.IsNullOrWhiteSpace(Value);

    public override string ToString() => Method.ToString();
}

internal interface IGitHubTokenSource
{
    GitHubToken Resolve();
}

internal sealed class GitHubTokenSource(GitHubOptions options) : IGitHubTokenSource
{
    private static readonly TimeSpan GhTimeout = TimeSpan.FromSeconds(5);
    private readonly Lazy<string?> ghToken = new(ReadGhToken);

    public GitHubToken Resolve()
    {
        var fromEnvironment = string.IsNullOrWhiteSpace(options.TokenEnv) ? null : Environment.GetEnvironmentVariable(options.TokenEnv);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return new GitHubToken(fromEnvironment.Trim(), GitHubTokenMethod.Environment);
        }

        return options.UseGhCli && ghToken.Value is { } fromGh ? new GitHubToken(fromGh, GitHubTokenMethod.GhCli) : GitHubToken.None;
    }

    private static string? ReadGhToken()
    {
        var gh = ExecutableLocator.Find("gh");
        if (gh is null)
        {
            return null;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = gh,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("auth");
        startInfo.ArgumentList.Add("token");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            if (!process.WaitForExit(GhTimeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            var token = process.StandardOutput.ReadToEnd().Trim();
            return process.ExitCode == 0 && token.Length > 0 ? token : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
