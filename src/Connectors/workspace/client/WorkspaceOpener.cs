using System.Diagnostics;
using TokyoWS.Connectors.Contract;
using TokyoWS.Connectors.Host;

namespace TokyoWS.Connectors.Workspace.Client;

internal sealed class WorkspaceOpener(ConnectorsOptions options) : IWorkspaceOpener
{
    public WorkspaceOpenResult Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new WorkspaceOpenResult(false, false, null, "Workspace path is empty.");
        }

        string canonical;
        try
        {
            canonical = Path.GetFullPath(path);
        }
        catch (Exception exception)
        {
            return new WorkspaceOpenResult(false, false, null, $"Invalid workspace path: {exception.Message}");
        }

        if (!Directory.Exists(canonical))
        {
            return new WorkspaceOpenResult(false, false, canonical, "Workspace directory does not exist.");
        }

        var resolved = ResolveFinalDirectory(canonical);
        var allowedRoots = AllowedRoots();
        if (!allowedRoots.Any(root => IsInsideOrEqual(root, resolved)))
        {
            return new WorkspaceOpenResult(false, false, resolved, "Path is outside the allowed workspace roots.");
        }

        return new WorkspaceOpenResult(true, false, resolved, null);
    }

    public WorkspaceOpenResult Open(string path, WorkspaceOpenTarget target)
    {
        var check = Validate(path);
        if (!check.Allowed || check.ResolvedPath is null)
        {
            return check;
        }

        try
        {
            var startInfo = target switch
            {
                WorkspaceOpenTarget.VsCode => new ProcessStartInfo
                {
                    FileName = OperatingSystem.IsWindows() ? "code.cmd" : "code",
                    Arguments = $"\"{check.ResolvedPath}\"",
                    UseShellExecute = OperatingSystem.IsWindows(),
                    WindowStyle = ProcessWindowStyle.Hidden,
                },
                WorkspaceOpenTarget.Explorer => new ProcessStartInfo
                {
                    FileName = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open",
                    Arguments = $"\"{check.ResolvedPath}\"",
                    UseShellExecute = OperatingSystem.IsWindows(),
                },
                _ => throw new ArgumentOutOfRangeException(nameof(target)),
            };
            Process.Start(startInfo);
            return new WorkspaceOpenResult(true, true, check.ResolvedPath, null);
        }
        catch (Exception exception)
        {
            return new WorkspaceOpenResult(true, false, check.ResolvedPath, $"Could not launch {target}: {exception.Message}");
        }
    }

    private List<string> AllowedRoots()
    {
        var roots = new List<string> { ResolveFinalDirectory(Path.GetFullPath(options.WorkspacesDirectory)) };
        foreach (var repo in options.Repositories)
        {
            if (!string.IsNullOrWhiteSpace(repo.LocalPath))
            {
                roots.Add(ResolveFinalDirectory(Path.GetFullPath(repo.LocalPath)));
            }
        }

        return roots;
    }

    private static string ResolveFinalDirectory(string fullPath)
    {
        try
        {
            var info = new DirectoryInfo(fullPath);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(target?.FullName ?? fullPath));
        }
        catch
        {
            return Path.TrimEndingDirectorySeparator(fullPath);
        }
    }

    private static bool IsInsideOrEqual(string root, string candidate)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(root, candidate, comparison))
        {
            return true;
        }

        var prefix = root + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, comparison);
    }
}
