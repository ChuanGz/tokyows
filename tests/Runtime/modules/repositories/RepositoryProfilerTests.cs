using TokyoWS.Runtime.Modules.Repositories.Domain;

namespace TokyoWS.Runtime.Modules.Repositories.Tests;

public sealed class RepositoryProfilerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "profiler-" + Guid.NewGuid().ToString("N"));

    public RepositoryProfilerTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Write(string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void AMissingFolderIsDescribedAsMissing() =>
        Assert.Equal("The folder does not exist.", RepositoryProfiler.Describe(Path.Combine(root, "nope")));

    [Fact]
    public void ItListsTheTopLevelSkippingToolFoldersAndQuotesTheReadme()
    {
        Directory.CreateDirectory(Path.Combine(root, "node_modules"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        Write("README.md", "# Title\nSecond line");

        var text = RepositoryProfiler.Describe(root);

        Assert.Contains("Top level: README.md, src/", text, StringComparison.Ordinal);
        Assert.DoesNotContain("node_modules", text, StringComparison.Ordinal);
        Assert.Contains("README:", text, StringComparison.Ordinal);
        Assert.Contains("  Second line", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ItDetectsTheStacksFromTheirManifests()
    {
        Write("App.csproj", "<Project />");
        Write("web/package.json", """{"dependencies":{"react":"1"},"devDependencies":{"vue":"1"}}""");
        Write("tool/package.json", "{}");
        Write("broken/package.json", "{not json");
        Write("node_modules/dep/package.json", """{"dependencies":{"react":"1"}}""");
        Write("go.mod", "module x");
        Write("Cargo.toml", "");
        Write("pom.xml", "");
        Write("pyproject.toml", "");

        var text = RepositoryProfiler.Describe(root);

        Assert.Contains(".NET", text, StringComparison.Ordinal);
        Assert.Contains("react (web)", text, StringComparison.Ordinal);
        Assert.Contains("vue (web)", text, StringComparison.Ordinal);
        Assert.Contains("Node.js (tool)", text, StringComparison.Ordinal);
        Assert.Contains("Node.js (broken)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("node_modules", text, StringComparison.Ordinal);
        Assert.Contains("Java/Maven", text, StringComparison.Ordinal);
        Assert.Contains("Go", text, StringComparison.Ordinal);
        Assert.Contains("Python", text, StringComparison.Ordinal);
        Assert.Contains("Rust", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderWithNothingRecognisableHasNoDetectedLine() =>
        Assert.DoesNotContain("Detected:", RepositoryProfiler.Describe(root), StringComparison.Ordinal);
}
