using System.Text.RegularExpressions;

namespace TokyoWS.Engine.Tests;

public sealed partial class ArchitectureTests
{
    private static readonly string Apps = Path.Combine(RepositoryRoot(), "src");

    private static readonly string[] PortedApps = ["Engine", "Runtime", "RuntimeContract", "Connectors", "ConnectorsContract", "Api", "web"];

    [GeneratedRegex(@"TokyoWS\.(?<app>Engine|Runtime)\.Modules\.(?<module>\w+)\.(?<part>Domain|Store|Adapters|Runners)\b")]
    private static partial Regex ModuleInternals();

    [Theory]
    [InlineData("Engine", "Engine")]
    [InlineData("Runtime", "Runtime")]
    public void ModulesUseOtherModulesOnlyThroughTheirContract(string app, string appNamespace)
    {
        var violations = new List<string>();
        foreach (var file in ProductionFiles(Path.Combine(Apps, app, "modules")))
        {
            var owner = OwningModule(Path.Combine(Apps, app, "modules"), file);
            foreach (Match match in ModuleInternals().Matches(File.ReadAllText(file)))
            {
                if (match.Groups["app"].Value == appNamespace && !string.Equals(match.Groups["module"].Value, owner, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Relative(file)} uses {match.Value}");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations.Distinct()));
    }

    [Fact]
    public void TheEngineReachesTheRuntimeAndConnectorsOnlyThroughTheirContracts()
    {
        var forbidden = new Regex(@"using TokyoWS\.(Runtime|Connectors)\.(?!Contract\b)");
        var violations = ProductionFiles(Path.Combine(Apps, "Engine"))
            .Where(file => forbidden.IsMatch(File.ReadAllText(file)))
            .Select(Relative)
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void NothingDependsOnTheOffice()
    {
        var projects = Directory.EnumerateFiles(Apps, "*.csproj", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(Apps, "package.json", SearchOption.AllDirectories));
        var dependents = projects
            .Where(file => !file.Contains("node_modules", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file).Contains("features/office", StringComparison.OrdinalIgnoreCase))
            .Select(Relative)
            .ToList();

        Assert.Empty(dependents);
    }

    [Fact]
    public void NoFolderUsesABannedName()
    {
        string[] banned = ["common", "shared", "utils", "helpers", "misc", "manager", "core", "service", "services"];
        var found = PortedApps.SelectMany(app => Directory.EnumerateDirectories(Path.Combine(Apps, app), "*", SearchOption.AllDirectories))
            .Where(directory => !directory.Contains("node_modules", StringComparison.Ordinal) && !IsBuildOutput(directory))
            .Where(directory => banned.Contains(Path.GetFileName(directory), StringComparer.OrdinalIgnoreCase))
            .Select(Relative)
            .ToList();

        Assert.Empty(found);
    }

    private static IEnumerable<string> ProductionFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file) && !file.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.EndsWith($"{Path.DirectorySeparatorChar}bin", StringComparison.Ordinal)
        || path.EndsWith($"{Path.DirectorySeparatorChar}obj", StringComparison.Ordinal);

    private static string OwningModule(string modulesRoot, string file) =>
        Path.GetRelativePath(modulesRoot, file).Split(Path.DirectorySeparatorChar)[0];

    private static string Relative(string path) => Path.GetRelativePath(Apps, path);

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TokyoWS.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The TokyoWS repository root was not found.");
    }
}
