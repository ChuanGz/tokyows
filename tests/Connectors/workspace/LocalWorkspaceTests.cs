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
    public async Task DirectCheckoutWorksOnATicketBranchInTheRepositoryAndLeavesTheIndexUntouched()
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
        Assert.Contains("## feature/DEMO-01", status.Output, StringComparison.Ordinal);
        Assert.Contains("?? Discount.cs", status.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(root, "copies")));
        Assert.False((await workspace.PrepareAsync("run_2", "service", null, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task ASnapshotKeepsTheWorkingTreeInAHiddenRefWithoutTouchingHeadOrIndex()
    {
        var service = Directory.CreateDirectory(Path.Combine(root, "snap")).FullName;
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "init", "-b", "main")).Succeeded);
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "commit", "--allow-empty", "-m", "Baseline")).Succeeded);
        var workspace = new LocalWorkspace(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "copies"),
            Repositories = [new RepositoryOptions { Key = "snap", LocalPath = service, DirectCheckout = true }],
        });
        var lease = (await workspace.PrepareAsync("run_1", "snap", null, CancellationToken.None)).Value!;
        await File.WriteAllTextAsync(Path.Combine(service, "Done.cs"), "class Done { }");
        var head = (await GitCli.RunAsync(service, CancellationToken.None, "rev-parse", "HEAD")).Output;

        var snapshot = await workspace.SnapshotAsync(lease, "run_1/att_1", CancellationToken.None);
        await File.WriteAllTextAsync(Path.Combine(service, "Half.cs"), "class Half {");
        var unfinished = await workspace.GetChangesSinceAsync(lease, snapshot.Value!, CancellationToken.None);

        Assert.True(snapshot.IsSuccess, snapshot.Error?.Message);
        Assert.Contains("+class Half {", unfinished.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Done.cs", unfinished.Value, StringComparison.Ordinal);
        Assert.Equal(snapshot.Value, (await GitCli.RunAsync(service, CancellationToken.None, "rev-parse", "refs/tokyows/run_1/att_1")).Output.Trim());
        Assert.Equal(head, (await GitCli.RunAsync(service, CancellationToken.None, "rev-parse", "HEAD")).Output);
        Assert.Equal(string.Empty, (await GitCli.RunAsync(service, CancellationToken.None, "diff", "--cached", "--name-only")).Output);
        Assert.False((await workspace.SnapshotAsync(lease, "../escape", CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task DirectCheckoutBranchesFromTheDefaultBranchReusesTheTicketBranchAndCommitsTheRun()
    {
        var service = Directory.CreateDirectory(Path.Combine(root, "shop")).FullName;
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "init", "-b", "main")).Succeeded);
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "commit", "--allow-empty", "-m", "Baseline")).Succeeded);
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "checkout", "-b", "spike")).Succeeded);
        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "commit", "--allow-empty", "-m", "Spike")).Succeeded);
        var main = (await GitCli.RunAsync(service, CancellationToken.None, "rev-parse", "main")).Output.Trim();
        var workspace = new LocalWorkspace(new ConnectorsOptions
        {
            RootDirectory = root,
            WorkspacesDirectory = Path.Combine(root, "copies"),
            Repositories = [new RepositoryOptions { Key = "shop", LocalPath = service, DirectCheckout = true, DefaultBranch = "main" }],
        });

        var first = (await workspace.PrepareAsync("run_1", "shop", "ECOM-01", CancellationToken.None)).Value!;
        Assert.Equal(main, first.BaseRevision);
        Assert.Null((await workspace.CommitAsync(first, "ECOM-01: nothing yet", CancellationToken.None)).Value);
        await File.WriteAllTextAsync(Path.Combine(service, "Cart.cs"), "class Cart { }");
        var commit = (await workspace.CommitAsync(first, "ECOM-01: Cart", CancellationToken.None)).Value;
        Assert.False(string.IsNullOrWhiteSpace(commit));
        Assert.Equal("ECOM-01: Cart", (await GitCli.RunAsync(service, CancellationToken.None, "log", "-1", "--format=%s")).Output.Trim());

        Assert.True((await GitCli.RunAsync(service, CancellationToken.None, "checkout", "--quiet", "main")).Succeeded);
        var again = (await workspace.PrepareAsync("run_2", "shop", "ECOM-01", CancellationToken.None)).Value!;
        Assert.Equal(commit, again.BaseRevision);
        Assert.Equal("feature/ECOM-01", (await GitCli.RunAsync(service, CancellationToken.None, "branch", "--show-current")).Output.Trim());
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
