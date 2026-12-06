using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal static class ScopeChecks
{
    private const int MaxListed = 10;
    private const string DiffHeader = "diff --git a/";
    private static readonly char[] Separators = [' ', '\t', '\r', '\n', '`', '\'', '"', '(', ')', '[', ']', '{', '}', '<', '>', ',', ';'];

    public static Finding? OutsidePlan(IReadOnlyList<string> plannedFiles, string diff)
    {
        if (plannedFiles.Count == 0)
        {
            return null;
        }

        var planned = plannedFiles.Select(Normalize).ToList();
        var outside = ChangedFiles(diff)
            .Where(path => !planned.Exists(plan => Covers(plan, path)))
            .ToList();
        return outside.Count == 0
            ? null
            : new Finding($"Changed files outside the design's planned files: {Listed(outside)}. The change summary should say why.", "minor", false, null, null);
    }

    public static Finding? MissingEvidencePaths(string workspacePath, AttemptResult result)
    {
        var root = Path.GetFullPath(workspacePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var missing = result.Evidence.SelectMany(item => new[] { item.Title, item.Content })
            .Concat(result.CriterionResults.Select(item => item.Evidence))
            .SelectMany(text => text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            .Select(CitedPath)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(path => !Exists(root, path))
            .ToList();
        return missing.Count == 0
            ? null
            : new Finding($"Evidence cites files that are not in the working copy: {Listed(missing)}.", "minor", false, null, null);
    }

    internal static IEnumerable<string> ChangedFiles(string diff) =>
        diff.ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.StartsWith(DiffHeader, StringComparison.Ordinal))
            .Select(line => line[(line.LastIndexOf(" b/", StringComparison.Ordinal) + 3)..])
            .Select(Normalize)
            .Distinct(StringComparer.Ordinal);

    internal static string? CitedPath(string token)
    {
        var path = WithoutLineNumbers(token.TrimEnd('.', ':'));
        if (!path.Contains('/', StringComparison.Ordinal) || path.StartsWith('/') || !path.All(IsPathChar))
        {
            return null;
        }

        var segments = path.Split('/');
        var name = segments[^1];
        var dot = name.LastIndexOf('.');
        var extension = dot < 1 ? string.Empty : name[(dot + 1)..];
        var plain = segments.All(segment => segment.Length > 0 && segment[0] != '.');
        return plain && extension.Length <= 8 && extension.Any(char.IsAsciiLetter) && extension.All(char.IsAsciiLetterOrDigit) ? path : null;
    }

    private static string WithoutLineNumbers(string token)
    {
        var path = token;
        for (var colon = path.LastIndexOf(':'); colon > 0 && colon < path.Length - 1 && path[(colon + 1)..].All(char.IsAsciiDigit); colon = path.LastIndexOf(':'))
        {
            path = path[..colon];
        }

        return path;
    }

    private static bool IsPathChar(char value) => char.IsAsciiLetterOrDigit(value) || value is '/' or '.' or '-' or '_';

    private static bool Exists(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        return !full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || File.Exists(full) || Directory.Exists(full);
    }

    private static bool Covers(string plan, string path) =>
        string.Equals(plan, path, StringComparison.OrdinalIgnoreCase)
        || (plan.EndsWith('/') && path.StartsWith(plan, StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string path)
    {
        var normalized = path.Trim().Replace('\\', '/');
        return normalized.StartsWith("./", StringComparison.Ordinal) ? normalized[2..] : normalized;
    }

    private static string Listed(List<string> paths) =>
        string.Join(", ", paths.Take(MaxListed)) + (paths.Count > MaxListed ? $" and {paths.Count - MaxListed} more" : string.Empty);
}
