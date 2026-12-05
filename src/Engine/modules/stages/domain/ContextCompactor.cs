using System.Globalization;
using System.Text;
using TokyoWS.Engine.Modules.Knowledge.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal static class ContextCompactor
{
    public const int DefaultMaxDiffLength = 12_000;
    public const int DefaultMaxKnowledgeLength = 3_600;
    public const int DefaultMaxKnowledgeExcerpt = 400;
    public const int DefaultMaxCompactOutputLength = 4_000;
    public const int DefaultMaxLogLines = 45;

    private static readonly string[] IgnoredFileNames =
    [
        "package-lock.json",
        "pnpm-lock.yaml",
        "yarn.lock",
        "packages.lock.json",
    ];

    private static readonly string[] IgnoredSuffixes =
    [
        ".Designer.cs",
        ".g.cs",
        ".g.i.cs",
        ".generated.cs",
        ".min.js",
        ".min.css",
        ".map",
    ];

    public static string FilterDiff(string diff, int maxLength = DefaultMaxDiffLength)
    {
        if (string.IsNullOrWhiteSpace(diff))
        {
            return diff;
        }

        var lines = diff.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var kept = new StringBuilder();
        var omittedFiles = new List<string>();
        var skipping = false;

        foreach (var line in lines)
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                var path = ExtractDiffPath(line);
                skipping = path is not null && IsNoisyFile(path);
                if (skipping)
                {
                    omittedFiles.Add(path!);
                    continue;
                }
            }

            if (!skipping)
            {
                kept.AppendLine(line);
            }
        }

        var body = kept.ToString().TrimEnd();
        if (body.Length > maxLength)
        {
            body = string.Concat(body.AsSpan(0, maxLength), "\n… (diff truncated for token budget)");
        }

        if (omittedFiles.Count > 0)
        {
            var note = $"\n[Omitted {omittedFiles.Count} lockfile/generated diff(s): {string.Join(", ", omittedFiles.Distinct(StringComparer.OrdinalIgnoreCase))}]";
            body = string.IsNullOrEmpty(body) ? note.TrimStart() : body + note;
        }

        return body;
    }

    public static string TrimLogOutput(string text, int maxLines = DefaultMaxLogLines)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length <= maxLines)
        {
            return text;
        }

        var errorLines = lines
            .Where(line =>
                line.Contains("error ", StringComparison.OrdinalIgnoreCase)
                || line.Contains("failed", StringComparison.OrdinalIgnoreCase)
                || line.Contains("exception", StringComparison.OrdinalIgnoreCase)
                || line.Contains("CS", StringComparison.Ordinal)
                || line.Contains("TS", StringComparison.Ordinal))
            .Take(maxLines / 2)
            .ToList();

        var tailCount = Math.Max(10, maxLines - errorLines.Count);
        var tail = lines.Skip(Math.Max(0, lines.Length - tailCount));
        var combined = new StringBuilder();
        combined.AppendLine(CultureInfo.InvariantCulture, $"[Trimmed {lines.Length} log lines to key errors + tail]");
        foreach (var line in errorLines)
        {
            combined.AppendLine(line);
        }

        if (errorLines.Count > 0)
        {
            combined.AppendLine("--- tail ---");
        }

        foreach (var line in tail)
        {
            combined.AppendLine(line);
        }

        return combined.ToString().TrimEnd();
    }

    public static string FormatKnowledge(KnowledgeSearch search, int maxLength = DefaultMaxKnowledgeLength)
    {
        var text = new StringBuilder();
        foreach (var hit in search.Hits)
        {
            var excerpt = hit.Excerpt.Length <= DefaultMaxKnowledgeExcerpt
                ? hit.Excerpt
                : string.Concat(hit.Excerpt.AsSpan(0, DefaultMaxKnowledgeExcerpt), "…");

            var entry = new StringBuilder();
            entry.Append("- [").Append(hit.Source).Append("] ").Append(hit.Title);
            if (hit.Url is not null)
            {
                entry.Append(" (").Append(hit.Url).Append(')');
            }

            entry.Append(": ").AppendLine(excerpt);

            if (text.Length + entry.Length > maxLength)
            {
                text.AppendLine("… (remaining knowledge hits omitted for token budget)");
                break;
            }

            text.Append(entry);
        }

        foreach (var failure in search.Failures)
        {
            text.Append("- ").Append(failure.Source).Append(" could not be searched (").Append(failure.Kind).AppendLine(").");
        }

        return text.Length == 0 ? "No related knowledge was found." : text.ToString().Trim();
    }

    public static string Clip(string text, int maxLength) =>
        text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, maxLength), "\n… (truncated for token budget)");

    private static string? ExtractDiffPath(string diffHeader)
    {
        var parts = diffHeader.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
        {
            return null;
        }

        var bPath = parts[^1];
        return bPath.StartsWith("b/", StringComparison.Ordinal) ? bPath[2..] : bPath;
    }

    private static bool IsNoisyFile(string path)
    {
        var fileName = Path.GetFileName(path);
        if (IgnoredFileNames.Any(ignored => string.Equals(fileName, ignored, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return IgnoredSuffixes.Any(suffix => fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
