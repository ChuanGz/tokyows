using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal static partial class StageReportWriter
{
    [GeneratedRegex("[^a-zA-Z0-9._-]+")]
    private static partial Regex UnsafeSegment();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    public static string? WriteIfApplicable(
        string? reportsRoot,
        RunRecord run,
        StageDefinition stage,
        AttemptRecord attempt,
        AttemptResult result,
        IReadOnlyList<EvidenceItem> evidence)
    {
        if (string.IsNullOrWhiteSpace(reportsRoot))
        {
            return null;
        }

        var prefix = stage.OutputKind switch
        {
            OutputKind.Analysis => "A",
            OutputKind.Design => "D",
            _ => null,
        };

        if (prefix is null || result.Status is not (AttemptStatus.Completed or AttemptStatus.NeedsDecision))
        {
            return null;
        }

        var rootFull = Path.GetFullPath(reportsRoot);
        var ticketSegment = SanitizeTicketKey(run.WorkItem.Reference.Key);
        var ticketDirectory = Path.GetFullPath(Path.Combine(rootFull, ticketSegment));
        if (!IsInsideRoot(rootFull, ticketDirectory))
        {
            throw new InvalidOperationException($"Refused to write report outside '{rootFull}'.");
        }

        Directory.CreateDirectory(ticketDirectory);

        var nextIndex = NextSequenceNumber(ticketDirectory, prefix);
        var topic = result.Decision?.Question ?? (string.IsNullOrWhiteSpace(result.Summary) ? stage.Name : result.Summary);
        var slug = Slugify(topic);
        var fileName = string.Create(CultureInfo.InvariantCulture, $"{prefix}-{nextIndex:00}-{slug}.md");
        var filePath = Path.GetFullPath(Path.Combine(ticketDirectory, fileName));
        if (!IsInsideRoot(ticketDirectory, filePath))
        {
            throw new InvalidOperationException($"Refused to write report file outside '{ticketDirectory}'.");
        }

        var markdown = RenderMarkdown(run, stage, attempt, result, evidence, prefix, nextIndex);
        File.WriteAllText(filePath, markdown, Encoding.UTF8);
        return filePath;
    }

    private static string RenderMarkdown(
        RunRecord run,
        StageDefinition stage,
        AttemptRecord attempt,
        AttemptResult result,
        IReadOnlyList<EvidenceItem> evidence,
        string prefix,
        int index)
    {
        var md = new StringBuilder();
        md.AppendLine(CultureInfo.InvariantCulture, $"# {prefix}-{index:00} · {stage.Name} — {run.WorkItem.Reference.Key}");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"- **Ticket:** {run.WorkItem.Reference.Key} — {run.WorkItem.Title}");
        md.AppendLine(CultureInfo.InvariantCulture, $"- **Run:** `{run.Id}` · **Attempt:** `{attempt.Id}` (round {attempt.Round})");
        md.AppendLine(CultureInfo.InvariantCulture, $"- **Stage:** {stage.Label}");
        md.AppendLine(CultureInfo.InvariantCulture, $"- **Author:** {attempt.AgentLabel}");
        md.AppendLine(CultureInfo.InvariantCulture, $"- **Status:** `{result.Status}`");
        if (result.RecommendedPath is { } routePath and not RoutePath.Standard)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"- **Recommended Path:** `{routePath}`{(string.IsNullOrWhiteSpace(result.RouteReason) ? string.Empty : $" — {result.RouteReason}")}");
        }

        md.AppendLine();

        if (!string.IsNullOrWhiteSpace(result.Summary))
        {
            md.AppendLine("## Summary");
            md.AppendLine();
            md.AppendLine(result.Summary.Trim());
            md.AppendLine();
        }

        if (result.Decision is { } decision)
        {
            md.AppendLine("## Clarification / Decision Needed (`team`)");
            md.AppendLine();
            md.AppendLine(CultureInfo.InvariantCulture, $"**Question:** {decision.Question}");
            md.AppendLine();
            md.AppendLine(CultureInfo.InvariantCulture, $"- **Recommendation:** {decision.Recommendation}");
            md.AppendLine(CultureInfo.InvariantCulture, $"- **Reason:** {decision.Reason}");
            md.AppendLine(CultureInfo.InvariantCulture, $"- **Consequence if wrong:** {decision.Consequence}");
            if (decision.Options.Count > 0)
            {
                md.AppendLine("- **Options:**");
                foreach (var option in decision.Options)
                {
                    md.AppendLine(CultureInfo.InvariantCulture, $"  - {option}");
                }
            }

            md.AppendLine();
        }

        if (result.Criteria.Count > 0)
        {
            md.AppendLine("## Acceptance Criteria");
            md.AppendLine();
            for (var i = 0; i < result.Criteria.Count; i++)
            {
                md.AppendLine(CultureInfo.InvariantCulture, $"{i + 1}. {result.Criteria[i]}");
            }

            md.AppendLine();
        }

        if (result.AffectedAreas.Count > 0)
        {
            md.AppendLine("## Affected Areas");
            md.AppendLine();
            md.AppendLine(string.Join(", ", result.AffectedAreas));
            md.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(result.InterfaceReference))
        {
            md.AppendLine("## Shared Interface Reference");
            md.AppendLine();
            md.AppendLine(result.InterfaceReference.Trim());
            md.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(result.Output))
        {
            md.AppendLine("## Details");
            md.AppendLine();
            md.AppendLine(result.Output.Trim());
            md.AppendLine();
        }

        if (evidence.Count > 0)
        {
            md.AppendLine("## Evidence");
            md.AppendLine();
            foreach (var item in evidence)
            {
                md.AppendLine(CultureInfo.InvariantCulture, $"### [{item.Kind}] {item.Title}");
                md.AppendLine();
                md.AppendLine(item.Content.Trim());
                md.AppendLine();
            }
        }

        return md.ToString();
    }

    private static int NextSequenceNumber(string ticketDirectory, string prefix)
    {
        var max = 0;
        var pattern = $"{prefix}-*.md";
        foreach (var file in Directory.EnumerateFiles(ticketDirectory, pattern, SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var parts = name.Split('-', 3);
            if (parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > max)
            {
                max = number;
            }
        }

        return max + 1;
    }

    private static string SanitizeTicketKey(string key)
    {
        var cleaned = UnsafeSegment().Replace((key ?? "unknown").Trim(), "-").Trim('-', '.');
        return string.IsNullOrWhiteSpace(cleaned) ? "unknown" : cleaned;
    }

    private static string Slugify(string text)
    {
        var slug = NonSlug().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slug))
        {
            return "report";
        }

        return slug.Length <= 48 ? slug : slug[..48].TrimEnd('-');
    }

    private static bool IsInsideRoot(string root, string candidate)
    {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }
}
