using System.Diagnostics;
using System.Text;

namespace TokyoWS.Connectors.Workspace.Client;

internal sealed record GitOutcome(int ExitCode, string Output, string Error)
{
    public bool Succeeded => ExitCode == 0;
}

internal static class GitCli
{
    public static Task<GitOutcome> RunAsync(string workingDirectory, CancellationToken cancellationToken, params string[] arguments) =>
        WithIndexAsync(null, workingDirectory, cancellationToken, arguments);

    public static async Task<GitOutcome> WithIndexAsync(string? index, string workingDirectory, CancellationToken cancellationToken, params string[] arguments)
    {
        var git = LocateGit();
        if (git is null)
        {
            return new GitOutcome(-1, string.Empty, "git could not start: it was not found on PATH.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = git,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (index is not null)
        {
            startInfo.Environment["GIT_INDEX_FILE"] = index;
        }
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["GIT_AUTHOR_NAME"] = "TokyoWS";
        startInfo.Environment["GIT_AUTHOR_EMAIL"] = "tokyows@localhost";
        startInfo.Environment["GIT_COMMITTER_NAME"] = "TokyoWS";
        startInfo.Environment["GIT_COMMITTER_EMAIL"] = "tokyows@localhost";

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            return new GitOutcome(-1, string.Empty, $"git could not start: {exception.Message}");
        }

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new GitOutcome(process.ExitCode, await output, await error);
    }

    private static string? LocateGit()
    {
        var names = OperatingSystem.IsWindows() ? new[] { "git.exe", "git.cmd" } : new[] { "git" };
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.GetFullPath(Path.Combine(directory, name));
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
