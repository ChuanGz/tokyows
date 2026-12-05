using TokyoWS.Connectors.Host;
using TokyoWS.Connectors.Workspace.Client;

namespace TokyoWS.Connectors.Workspace.Tests;

public sealed class LocalWorkspaceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tokyows-workspace-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ARunGetsItsOwnCopyAndTheDiffShowsOnlyItsChanges()
    {
        var source = Path.Combine(root, "source");
        Directory.CreateDirectory(Path.Combine(source, "src"));
        Directory.CreateDirectory(Path.Combine(source, "bin"));
        await File.WriteAllTextAsync(Path.Combine(source, "src", "Price.cs"), "class Price { }\n");
        await File.WriteAllTextAsync(Path.Combine(source, "bin", "old.dll"), "binary");
        var workspace = new LocalWorkspace(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "workspaces"),
            Repositories = [new RepositoryOptions { Key = "shop", LocalPath = source }],
        });

        var lease = (await workspace.PrepareAsync("run_1", "shop", null, CancellationToken.None)).Value!;
        Assert.False(File.Exists(Path.Combine(lease.Path, "bin", "old.dll")));

        await File.WriteAllTextAsync(Path.Combine(lease.Path, "src", "Price.cs"), "class Price { decimal Discount; }\n");
        await File.WriteAllTextAsync(Path.Combine(lease.Path, "src", "Discount.cs"), "class Discount { }\n");
        var diff = (await workspace.GetChangesAsync(lease, CancellationToken.None)).Value!;

        Assert.Contains("+class Price { decimal Discount; }", diff, StringComparison.Ordinal);
        Assert.Contains("src/Discount.cs", diff, StringComparison.Ordinal);
        Assert.Equal("class Price { }\n", await File.ReadAllTextAsync(Path.Combine(source, "src", "Price.cs")));

        var again = (await workspace.PrepareAsync("run_1", "shop", null, CancellationToken.None)).Value!;
        Assert.Equal(lease.BaseRevision, again.BaseRevision);
        Assert.Contains("Discount", await File.ReadAllTextAsync(Path.Combine(again.Path, "src", "Price.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MemberRepositoriesKeepTheirOwnFoldersOnTheTicketBranch()
    {
        var source = Path.Combine(root, "CM");
        Directory.CreateDirectory(Path.Combine(source, "backend", "src"));
        Directory.CreateDirectory(Path.Combine(source, "frontend", "node_modules"));
        Directory.CreateDirectory(Path.Combine(source, "other"));
        await File.WriteAllTextAsync(Path.Combine(source, "backend", "src", "Api.cs"), "class Api { }\n");
        await File.WriteAllTextAsync(Path.Combine(source, "frontend", "app.ts"), "export {};\n");
        await File.WriteAllTextAsync(Path.Combine(source, "other", "skip.txt"), "not a member");
        var workspace = new LocalWorkspace(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "workspaces"),
            Repositories = [new RepositoryOptions { Key = "goal-tracker", LocalPath = source, Members = ["backend", "frontend"] }],
        });

        var lease = (await workspace.PrepareAsync("run_1", "goal-tracker", "GOAL-7", CancellationToken.None)).Value!;

        Assert.True(File.Exists(Path.Combine(lease.Path, "backend", "src", "Api.cs")));
        Assert.True(File.Exists(Path.Combine(lease.Path, "frontend", "app.ts")));
        Assert.False(Directory.Exists(Path.Combine(lease.Path, "other")));
        Assert.False(Directory.Exists(Path.Combine(lease.Path, "frontend", "node_modules")));
        Assert.Equal("ref: refs/heads/feature/GOAL-7", (await File.ReadAllTextAsync(Path.Combine(lease.Path, ".git", "HEAD"))).Trim());
    }

    [Fact]
    public async Task DirectCheckoutUsesTheServiceBranchAndLeavesTheIndexUntouched()
    {
        var service = Directory.CreateDirectory(Path.Combine(root, "service")).FullName;
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "init", "-b", "service-branch")).Succeeded);
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "commit", "--allow-empty", "-m", "Baseline")).Succeeded);
        var workspace = new LocalWorkspace(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "copies"),
            Repositories = [new RepositoryOptions { Key = "service", LocalPath = service, DirectCheckout = true }],
        });

        var result = await workspace.PrepareAsync("run_1", "service", "DEMO-01", CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(service, result.Value!.Path);
        await File.WriteAllTextAsync(Path.Combine(result.Value.Path, "Discount.cs"), "class Discount { }");
        var diff = await workspace.GetChangesAsync(result.Value, CancellationToken.None);
        Assert.Contains("+class Discount", diff.Value, StringComparison.Ordinal);
        var status = await GitCli.RunAsync(service, CancellationToken.None, "status", "--porcelain", "--branch");
        Assert.Contains("## service-branch", status.Output, StringComparison.Ordinal);
        Assert.Contains("?? Discount.cs", status.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(root, "copies")));
        Assert.False((await workspace.PrepareAsync("run_2", "service", null, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task AnUnknownRepositoryIsReported()
    {
        var workspace = new LocalWorkspace(new ConnectorsOptions { RootDirectory = root, WorkspacesDirectory = Path.Combine(root, "workspaces") });

        var result = await workspace.PrepareAsync("run_1", "missing", null, CancellationToken.None);

        Assert.False(result.IsSuccess);
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
