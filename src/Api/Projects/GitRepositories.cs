using System.Diagnostics;

namespace TokyoWS.Api.Projects;

internal sealed record RepositoryStatus(string Path, bool Exists, bool IsGitRoot, string? Branch, string? DefaultBranch, string? Remote, bool Clean, string? Problem);

internal sealed record GitOutcome(bool Succeeded, string Output, string Error);

internal static class GitRepositories
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CloneTimeout = TimeSpan.FromMinutes(15);

    public static async Task<RepositoryStatus> InspectAsync(string path, CancellationToken cancellationToken)
    {
        var full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        if (!Directory.Exists(full))
        {
            return new RepositoryStatus(full, false, false, null, null, null, false, "The folder does not exist.");
        }

        var top = await RunAsync(full, ShortTimeout, cancellationToken, "rev-parse", "--show-toplevel");
        if (!top.Succeeded || !SamePath(top.Output.Trim(), full))
        {
            return new RepositoryStatus(full, true, false, null, null, null, false, "The folder is not the root of a Git working tree.");
        }

        var branch = await RunAsync(full, ShortTimeout, cancellationToken, "branch", "--show-current");
        var remote = await RunAsync(full, ShortTimeout, cancellationToken, "remote", "get-url", "origin");
        var status = await RunAsync(full, ShortTimeout, cancellationToken, "status", "--porcelain", "--untracked-files=all");
        var current = Value(branch);
        return new RepositoryStatus(
            full,
            true,
            true,
            current,
            await DefaultBranchAsync(full, current, cancellationToken),
            Value(remote),
            status.Succeeded && status.Output.Trim().Length == 0,
            status.Succeeded ? null : status.Error.Trim());
    }

    public static async Task<GitOutcome> CloneAsync(string url, string target, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
        return await RunAsync(System.IO.Path.GetDirectoryName(target)!, CloneTimeout, cancellationToken, "clone", "--quiet", url, target);
    }

    private static async Task<string?> DefaultBranchAsync(string path, string? current, CancellationToken cancellationToken)
    {
        var head = await RunAsync(path, ShortTimeout, cancellationToken, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD");
        var remoteHead = Value(head);
        return remoteHead is null ? current : remoteHead[(remoteHead.IndexOf('/', StringComparison.Ordinal) + 1)..];
    }

    private static string? Value(GitOutcome outcome) =>
        outcome.Succeeded && outcome.Output.Trim().Length > 0 ? outcome.Output.Trim() : null;

    private static bool SamePath(string left, string right) =>
        string.Equals(
            System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(left)),
            System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(right)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static async Task<GitOutcome> RunAsync(string directory, TimeSpan timeout, CancellationToken cancellationToken, params string[] arguments)
    {
        var git = ExecutableLocator.Find("git");
        if (git is null)
        {
            return new GitOutcome(false, string.Empty, "git was not found on PATH.");
        }

        var start = new ProcessStartInfo(git)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("Git could not be started.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            return new GitOutcome(false, string.Empty, exception.Message);
        }

        using (process)
        {
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timer.Token);
                var error = process.StandardError.ReadToEndAsync(timer.Token);
                await process.WaitForExitAsync(timer.Token);
                return new GitOutcome(process.ExitCode == 0, await output, await error);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new GitOutcome(false, string.Empty, "Git did not finish in time.");
            }
        }
    }
}
