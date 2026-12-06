using TokyoWS.Connectors.Kernel;

namespace TokyoWS.Connectors.Tests;

public sealed class ExecutableLocatorTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "locator-" + Guid.NewGuid().ToString("N"));

    public ExecutableLocatorTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private string Tool(string name)
    {
        var path = Path.Combine(directory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    [Fact]
    public void ItReturnsTheAbsolutePathOfAToolOnTheSearchPath()
    {
        var tool = Tool("mytool");

        Assert.Equal(tool, ExecutableLocator.Find("mytool", directory));
    }

    [Fact]
    public void ItSkipsRelativeSearchDirectoriesAndMissingTools()
    {
        Tool("mytool");

        Assert.Null(ExecutableLocator.Find("mytool", "relative" + Path.PathSeparator + "."));
        Assert.Null(ExecutableLocator.Find("absent", directory));
        Assert.Null(ExecutableLocator.Find("mytool", null));
    }

    [Fact]
    public void ItUsesTheProcessPathWhenNoneIsGiven() => Assert.NotNull(ExecutableLocator.Find("dotnet"));
}
