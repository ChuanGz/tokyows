using TokyoWS.Connectors.Contract;

namespace TokyoWS.Connectors.WorkItems.Mapping;

internal static class LocalWorkItemMapping
{
    public static WorkItem Parse(string key, string markdown, string path)
    {
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        var titleIndex = Array.FindIndex(lines, line => line.StartsWith("# ", StringComparison.Ordinal));
        var title = titleIndex >= 0 ? lines[titleIndex][2..].Trim() : key;
        var description = string.Join('\n', lines.Where((_, index) => index != titleIndex)).Trim();
        return new WorkItem(
            new WorkReference("local", key),
            title,
            description,
            new Uri(Path.GetFullPath(path)).AbsoluteUri,
            new Dictionary<string, string>(StringComparer.Ordinal),
            []);
    }
}
