using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Flows.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Domain;

internal static partial class StageReports
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    public static async Task<string?> AddIfApplicableAsync(
        DbSession session,
        RunRecord run,
        StageDefinition stage,
        AttemptRecord attempt,
        AttemptResult result,
        IReadOnlyList<EvidenceItem> evidence,
        DateTimeOffset now)
    {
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

        var workKey = run.WorkItem.Reference.Key;
        var last = await session.ScalarAsync<long?>("SELECT MAX(sequence) FROM stage_reports WHERE work_key = @workKey AND prefix = @prefix", new { workKey, prefix });
        var sequence = (int)(last ?? 0) + 1;
        var topic = result.Decision?.Question ?? (string.IsNullOrWhiteSpace(result.Summary) ? stage.Name : result.Summary);
        var name = string.Create(CultureInfo.InvariantCulture, $"{prefix}-{sequence:00}-{Slugify(topic)}.md");
        await session.ExecuteAsync(
            """
            INSERT INTO stage_reports (id, run_id, attempt_id, work_key, prefix, sequence, name, content, created_at)
            VALUES (@Id, @RunId, @AttemptId, @WorkKey, @Prefix, @Sequence, @Name, @Content, @Now)
            """,
            new
            {
                Id = Ids.New("rpt"),
                RunId = run.Id,
                AttemptId = attempt.Id,
                WorkKey = workKey,
                Prefix = prefix,
                Sequence = sequence,
                Name = name,
                Content = RenderMarkdown(run, stage, attempt, result, evidence, prefix, sequence),
                Now = now,
            });
        return name;
    }

    public static Task<IReadOnlyList<StageReport>> ListAsync(DbSession session, string workKey) =>
        session.QueryAsync(
            "SELECT name, prefix, content, created_at FROM stage_reports WHERE work_key = @workKey ORDER BY prefix, sequence",
            reader => new StageReport(reader.Required("name"), reader.Required("prefix"), reader.Required("content"), reader.Time("created_at")),
            new { workKey });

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

        if (result.PlannedFiles.Count > 0)
        {
            md.AppendLine("## Planned Files");
            md.AppendLine();
            md.AppendLine(string.Join(", ", result.PlannedFiles.Select(path => $"`{path}`")));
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

    private static string Slugify(string text)
    {
        var slug = NonSlug().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slug))
        {
            return "report";
        }

        return slug.Length <= 48 ? slug : slug[..48].TrimEnd('-');
    }
}
