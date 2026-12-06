using System.Text.RegularExpressions;
using TokyoWS.Connectors.Contract;

namespace TokyoWS.Connectors.WorkItems.Mapping;

internal static partial class LocalWorkItemMapping
{
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\*{0,2}Blocked by:?\*{0,2}\s*(?<keys>[A-Za-z0-9_\-, ]+)", RegexOptions.IgnoreCase)]
    private static partial Regex BlockedByLine();

    [GeneratedRegex(@"\*\*(?<name>Status|Assignee|Type):\*\*[ \t]*(?<value>[^\r\n(]+)")]
    private static partial Regex FieldLine();

    public static bool IsKey(string key) => KeyPattern().IsMatch(key);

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

    public static IReadOnlyDictionary<string, string> Fields(string markdown) =>
        FieldLine().Matches(markdown).GroupBy(match => match.Groups["name"].Value).ToDictionary(group => group.Key, group => group.First().Groups["value"].Value.Trim());

    public static IReadOnlyList<string> BlockedBy(string key, string markdown) =>
        BlockedByLine().Matches(markdown)
            .SelectMany(match => match.Groups["keys"].Value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(candidate => candidate != key && IsKey(candidate) && candidate.Any(char.IsDigit))
            .Distinct()
            .ToList();
}
