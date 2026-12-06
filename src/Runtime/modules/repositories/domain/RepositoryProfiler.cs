using System.Text;
using System.Text.Json;

namespace TokyoWS.Runtime.Modules.Repositories.Domain;

internal static class RepositoryProfiler
{
    private const int MaxEntries = 40;
    private const int ReadmeLines = 25;
    private static readonly string[] Skipped = [".git", "node_modules", "bin", "obj", "dist", ".vs", ".idea"];
    private static readonly string[] DependencySections = ["dependencies", "devDependencies"];
    private static readonly string[] Frameworks = ["@angular/core", "react", "vue", "next", "svelte", "express", "@nestjs/core"];

    public static string Describe(string path)
    {
        var text = new StringBuilder();
        if (!Directory.Exists(path))
        {
            return "The folder does not exist.";
        }

        var root = new DirectoryInfo(path);
        var entries = root.EnumerateFileSystemInfos()
            .Where(entry => !Skipped.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxEntries)
            .Select(entry => entry is DirectoryInfo ? entry.Name + "/" : entry.Name);
        text.AppendLine("Top level: " + string.Join(", ", entries));
        var stacks = Stacks(root).ToList();
        if (stacks.Count > 0)
        {
            text.AppendLine("Detected: " + string.Join(", ", stacks));
        }

        var readme = root.EnumerateFiles("README*").FirstOrDefault();
        if (readme is not null)
        {
            text.AppendLine("README:");
            foreach (var line in File.ReadLines(readme.FullName).Take(ReadmeLines))
            {
                text.AppendLine("  " + line);
            }
        }

        return text.ToString();
    }

    private static IEnumerable<string> Stacks(DirectoryInfo root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
        if (root.EnumerateFiles("*.sln*", options).Any() || root.EnumerateFiles("*.csproj", options).Any())
        {
            yield return ".NET";
        }

        foreach (var manifest in root.EnumerateFiles("package.json", options).Where(file => !file.FullName.Contains("node_modules", StringComparison.OrdinalIgnoreCase)).Take(5))
        {
            foreach (var framework in PackageFrameworks(manifest.FullName))
            {
                yield return $"{framework} ({Path.GetRelativePath(root.FullName, manifest.DirectoryName!)})";
            }
        }

        foreach (var (file, stack) in new[] { ("pom.xml", "Java/Maven"), ("go.mod", "Go"), ("pyproject.toml", "Python"), ("Cargo.toml", "Rust") })
        {
            if (root.EnumerateFiles(file, options).Any())
            {
                yield return stack;
            }
        }
    }

    private static List<string> PackageFrameworks(string manifest)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            var names = DependencySections
                .Where(section => document.RootElement.TryGetProperty(section, out var value) && value.ValueKind == JsonValueKind.Object)
                .SelectMany(section => document.RootElement.GetProperty(section).EnumerateObject().Select(property => property.Name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Frameworks.Where(names.Contains).DefaultIfEmpty("Node.js").ToList();
        }
        catch (JsonException)
        {
            return ["Node.js"];
        }
    }
}
