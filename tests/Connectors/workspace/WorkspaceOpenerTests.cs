using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Workspace.Client;

namespace TokyoWS.Connectors.Workspace.Tests;

public sealed class WorkspaceOpenerTests
{
    [Fact]
    public void AllowsDirectoryInsideWorkspacesRootAndRejectsOutsidePaths()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tokyows-open-{Guid.NewGuid():N}");
        var workspaces = Path.Combine(root, "workspaces");
        var inside = Path.Combine(workspaces, "run_1");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(inside);
        Directory.CreateDirectory(outside);

        try
        {
            var opener = new WorkspaceOpener(new ConnectorsOptions { RootDirectory = root, WorkspacesDirectory = workspaces });

            var ok = opener.Validate(inside);
            Assert.True(ok.Allowed);
            Assert.Null(ok.Error);

            var escaped = opener.Validate(outside);
            Assert.False(escaped.Allowed);
            Assert.Contains("outside", escaped.Error, StringComparison.OrdinalIgnoreCase);

            var traversal = opener.Validate(Path.Combine(workspaces, "..", "outside"));
            Assert.False(traversal.Allowed);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
