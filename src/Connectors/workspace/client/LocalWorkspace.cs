using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;

namespace TokyoWS.Connectors.Workspace.Client;

internal sealed class LocalWorkspace(ConnectorsOptions options) : IWorkspace
{
    private const string Connector = "workspace";
    private const string BaseMarker = ".tokyows-base";
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase) { ".git", "bin", "obj", "node_modules", ".vs", "dist" };

    public async Task<ConnectorResult<WorkspaceLease>> PrepareAsync(string runId, string repositoryKey, string? workKey, CancellationToken cancellationToken)
    {
        var repository = options.Repositories.FirstOrDefault(item => string.Equals(item.Key, repositoryKey, StringComparison.OrdinalIgnoreCase));
        if (repository is null)
        {
            return Fail<WorkspaceLease>(ConnectorErrorKind.Invalid, $"Repository '{repositoryKey}' is not configured.");
        }

        if (!Directory.Exists(repository.LocalPath))
        {
            return Fail<WorkspaceLease>(ConnectorErrorKind.NotFound, $"The source path '{repository.LocalPath}' does not exist.");
        }

        if (repository.DirectCheckout)
        {
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repository.LocalPath));
            if (repository.Members.Count > 0 || !Path.Exists(Path.Combine(path, ".git")))
            {
                return Fail<WorkspaceLease>(ConnectorErrorKind.Invalid, "Direct checkout requires the root of one Git working tree.");
            }

            var status = await GitCli.RunAsync(path, cancellationToken, "status", "--porcelain", "--untracked-files=all");
            if (!status.Succeeded || status.Output.Length > 0)
            {
                return Fail<WorkspaceLease>(ConnectorErrorKind.Invalid, status.Succeeded ? "The direct checkout has existing changes. A clean baseline is required to attribute the run's diff." : status.Error.Trim());
            }

            if (!string.IsNullOrWhiteSpace(workKey))
            {
                var switched = await SwitchBranchAsync(path, BranchName(workKey), repository.DefaultBranch, cancellationToken);
                if (switched is not null)
                {
                    return Fail<WorkspaceLease>(ConnectorErrorKind.Unavailable, switched);
                }
            }

            var revision = await GitCli.RunAsync(path, cancellationToken, "rev-parse", "--verify", "HEAD");
            return revision.Succeeded
                ? ConnectorResult.Ok<WorkspaceLease>(new WorkspaceLease(runId, repository.Key, path, revision.Output.Trim()))
                : Fail<WorkspaceLease>(ConnectorErrorKind.Invalid, revision.Error.Trim());
        }

        var target = Path.Combine(options.WorkspacesDirectory, Safe(runId), Safe(repository.Key));
        var marker = Path.Combine(target, ".git", BaseMarker);
        if (File.Exists(marker))
        {
            return ConnectorResult.Ok<WorkspaceLease>(new WorkspaceLease(runId, repository.Key, target, (await File.ReadAllTextAsync(marker, cancellationToken)).Trim()));
        }

        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var missing = repository.Members.FirstOrDefault(member => !Directory.Exists(Path.Combine(repository.LocalPath, member)));
        if (missing is not null)
        {
            return Fail<WorkspaceLease>(ConnectorErrorKind.NotFound, $"The member folder '{missing}' does not exist under '{repository.LocalPath}'.");
        }

        var prepared = repository.Members.Count > 0
            ? await CopyAndCommitAsync(repository.Members.Select(member => (Path.Combine(repository.LocalPath, member), member)).ToList(), target, cancellationToken)
            : Directory.Exists(Path.Combine(repository.LocalPath, ".git"))
                ? await CloneAsync(repository.LocalPath, target, cancellationToken)
                : await CopyAndCommitAsync([(repository.LocalPath, string.Empty)], target, cancellationToken);
        if (prepared is not null)
        {
            return Fail<WorkspaceLease>(ConnectorErrorKind.Unavailable, prepared);
        }

        if (!string.IsNullOrWhiteSpace(workKey))
        {
            var branch = await GitCli.RunAsync(target, cancellationToken, "checkout", "--quiet", "-B", BranchName(workKey));
            if (!branch.Succeeded)
            {
                return Fail<WorkspaceLease>(ConnectorErrorKind.Unavailable, $"Could not create the branch: {branch.Error.Trim()}");
            }
        }

        var head = await GitCli.RunAsync(target, cancellationToken, "rev-parse", "HEAD");
        if (!head.Succeeded)
        {
            return Fail<WorkspaceLease>(ConnectorErrorKind.Unavailable, $"Could not read the base revision: {head.Error.Trim()}");
        }

        var baseRevision = head.Output.Trim();
        await File.WriteAllTextAsync(marker, baseRevision, cancellationToken);
        return ConnectorResult.Ok<WorkspaceLease>(new WorkspaceLease(runId, repository.Key, target, baseRevision));
    }

    public Task<ConnectorResult<string>> GetChangesAsync(WorkspaceLease lease, CancellationToken cancellationToken) =>
        GetChangesSinceAsync(lease, lease.BaseRevision, cancellationToken);

    public async Task<ConnectorResult<string>> GetChangesSinceAsync(WorkspaceLease lease, string revision, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(lease.Path))
        {
            return Fail<string>(ConnectorErrorKind.NotFound, $"The working copy '{lease.Path}' does not exist.");
        }

        var index = Path.Combine(Path.GetTempPath(), $"tokyows-index-{Guid.NewGuid():N}");
        try
        {
            var baseline = await GitCli.WithIndexAsync(index, lease.Path, cancellationToken, "read-tree", revision);
            if (!baseline.Succeeded)
            {
                return Fail<string>(ConnectorErrorKind.Unavailable, baseline.Error.Trim());
            }

            var add = await GitCli.WithIndexAsync(index, lease.Path, cancellationToken, "add", "--intent-to-add", "--all");
            if (!add.Succeeded)
            {
                return Fail<string>(ConnectorErrorKind.Unavailable, add.Error.Trim());
            }

            var diff = await GitCli.WithIndexAsync(index, lease.Path, cancellationToken, "diff", "--no-color", revision, "--", ".", ":(exclude)bin", ":(exclude)obj");
            return diff.Succeeded ? ConnectorResult.Ok<string>(diff.Output) : Fail<string>(ConnectorErrorKind.Unavailable, diff.Error.Trim());
        }
        finally
        {
            File.Delete(index);
        }
    }

    public async Task<ConnectorResult<string>> SnapshotAsync(WorkspaceLease lease, string name, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(lease.Path))
        {
            return Fail<string>(ConnectorErrorKind.NotFound, $"The working copy '{lease.Path}' does not exist.");
        }

        if (name.Length == 0 || name.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '/')) || name.Contains("//", StringComparison.Ordinal))
        {
            return Fail<string>(ConnectorErrorKind.Invalid, $"'{name}' is not a valid snapshot name.");
        }

        var index = Path.Combine(Path.GetTempPath(), $"tokyows-index-{Guid.NewGuid():N}");
        try
        {
            var live = await GitCli.RunAsync(lease.Path, cancellationToken, "rev-parse", "--path-format=absolute", "--git-path", "index");
            if (live.Succeeded && File.Exists(live.Output.Trim()))
            {
                File.Copy(live.Output.Trim(), index);
            }

            foreach (var arguments in new[] { new[] { "read-tree", "--reset", "HEAD" }, ["add", "--all"] })
            {
                var step = await GitCli.WithIndexAsync(index, lease.Path, cancellationToken, arguments);
                if (!step.Succeeded)
                {
                    return Fail<string>(ConnectorErrorKind.Unavailable, $"git {arguments[0]} failed: {step.Error.Trim()}");
                }
            }

            var tree = await GitCli.WithIndexAsync(index, lease.Path, cancellationToken, "write-tree");
            var commit = tree.Succeeded
                ? await GitCli.RunAsync(lease.Path, cancellationToken, "commit-tree", tree.Output.Trim(), "-p", "HEAD", "-m", $"TokyoWS snapshot {name}")
                : tree;
            if (!commit.Succeeded)
            {
                return Fail<string>(ConnectorErrorKind.Unavailable, commit.Error.Trim());
            }

            var revision = commit.Output.Trim();
            var saved = await GitCli.RunAsync(lease.Path, cancellationToken, "update-ref", $"refs/tokyows/{name}", revision);
            return saved.Succeeded ? ConnectorResult.Ok<string>(revision) : Fail<string>(ConnectorErrorKind.Unavailable, saved.Error.Trim());
        }
        finally
        {
            File.Delete(index);
        }
    }

    public async Task<ConnectorResult<string?>> CommitAsync(WorkspaceLease lease, string message, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(lease.Path))
        {
            return Fail<string?>(ConnectorErrorKind.NotFound, $"The working copy '{lease.Path}' does not exist.");
        }

        var status = await GitCli.RunAsync(lease.Path, cancellationToken, "status", "--porcelain", "--untracked-files=all");
        if (!status.Succeeded)
        {
            return Fail<string?>(ConnectorErrorKind.Unavailable, status.Error.Trim());
        }

        if (status.Output.Trim().Length == 0)
        {
            return ConnectorResult.Ok<string?>(null);
        }

        foreach (var arguments in new[] { new[] { "add", "--all" }, ["commit", "--quiet", "-m", message] })
        {
            var outcome = await GitCli.RunAsync(lease.Path, cancellationToken, arguments);
            if (!outcome.Succeeded)
            {
                return Fail<string?>(ConnectorErrorKind.Unavailable, $"git {arguments[0]} failed: {outcome.Error.Trim()}");
            }
        }

        var head = await GitCli.RunAsync(lease.Path, cancellationToken, "rev-parse", "HEAD");
        return ConnectorResult.Ok<string?>(head.Succeeded ? head.Output.Trim() : null);
    }

    private static async Task<string?> SwitchBranchAsync(string path, string branch, string? defaultBranch, CancellationToken cancellationToken)
    {
        var exists = await GitCli.RunAsync(path, cancellationToken, "rev-parse", "--verify", "--quiet", "refs/heads/" + branch);
        var arguments = exists.Succeeded
            ? new[] { "checkout", "--quiet", branch }
            : string.IsNullOrWhiteSpace(defaultBranch) ? ["checkout", "--quiet", "-b", branch] : ["checkout", "--quiet", "-b", branch, defaultBranch];
        var outcome = await GitCli.RunAsync(path, cancellationToken, arguments);
        return outcome.Succeeded ? null : $"Could not switch to {branch}: {outcome.Error.Trim()}";
    }

    private static async Task<string?> CloneAsync(string source, string target, CancellationToken cancellationToken)
    {
        var clone = await GitCli.RunAsync(Path.GetDirectoryName(target)!, cancellationToken, "clone", "--local", "--quiet", source, target);
        return clone.Succeeded ? null : $"git clone failed: {clone.Error.Trim()}";
    }

    public static string BranchName(string workKey) =>
    "feature/" + new string(workKey.Trim().Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.' ? character : '-').ToArray());

    private static async Task<string?> CopyAndCommitAsync(IReadOnlyList<(string Source, string Folder)> parts, string target, CancellationToken cancellationToken)
    {
        var root = Directory.CreateDirectory(target);
        foreach (var (source, folder) in parts)
        {
            Copy(new DirectoryInfo(source), folder.Length == 0 ? root : root.CreateSubdirectory(folder));
        }

        foreach (var arguments in new[]
        {
            new[] { "init", "--quiet" },
            ["add", "--all"],
            ["commit", "--quiet", "--allow-empty", "-m", "TokyoWS base"],
        })
        {
            var outcome = await GitCli.RunAsync(target, cancellationToken, arguments);
            if (!outcome.Succeeded)
            {
                return $"git {arguments[0]} failed: {outcome.Error.Trim()}";
            }
        }

        return null;
    }

    private static void Copy(DirectoryInfo source, DirectoryInfo target)
    {
        foreach (var file in source.EnumerateFiles())
        {
            file.CopyTo(Path.Combine(target.FullName, file.Name), overwrite: true);
        }

        foreach (var directory in source.EnumerateDirectories().Where(directory => !SkippedFolders.Contains(directory.Name)))
        {
            Copy(directory, target.CreateSubdirectory(directory.Name));
        }
    }

    private static string Safe(string value) =>
        new(value.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_').ToArray());

    private static ConnectorResult<T> Fail<T>(ConnectorErrorKind kind, string message) => ConnectorResult.Fail<T>(Connector, kind, message);
}
