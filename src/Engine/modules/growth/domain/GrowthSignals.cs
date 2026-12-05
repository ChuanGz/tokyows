using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Crew.Contract;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Engine.Modules.Growth.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Growth.Domain;

internal sealed class GrowthSignals(IRuns runs, IStages stages, IEvidence evidence, IEscalations escalations, IAgents agents)
{
    private const int RecentRuns = 100;
    private const int Threshold = 2;
    private const int MaxExamples = 3;

    public async Task<IReadOnlyList<GrowthSignal>> FindAsync(DbSession session, DateTimeOffset? from = null, DateTimeOffset? to = null, int threshold = Threshold)
    {
        bool InWindow(DateTimeOffset at) => (from is null || at >= from) && (to is null || at < to);
        var team = await agents.CurrentAsync(session);
        var failures = new List<(string Role, string Stage, string RunId, string Example)>();
        var reworks = new List<(string Root, string RunId, string Example)>();
        var corrections = new List<(string RunId, string Example)>();

        foreach (var run in await runs.ListAsync(session, new RunFilter(Limit: RecentRuns)))
        {
            foreach (var attempt in await stages.AttemptsAsync(session, run.Id))
            {
                if (attempt.State == AttemptState.Failed && InWindow(attempt.CreatedAt))
                {
                    failures.Add((attempt.RoleKey, attempt.StageKey, run.Id, attempt.Summary ?? "Failed without a summary."));
                }
            }

            foreach (var finding in await evidence.FindingsAsync(session, run.Id))
            {
                if (finding.RootStage is { } root && finding.Disposition.StartsWith("rework:", StringComparison.Ordinal) && InWindow(finding.CreatedAt))
                {
                    reworks.Add((root, run.Id, finding.Text));
                }
            }

            foreach (var guidance in await escalations.ForRunAsync(session, run.Id))
            {
                if (guidance.FeedbackVerdict == "corrected" && InWindow(guidance.AnsweredAt ?? guidance.CreatedAt))
                {
                    corrections.Add((run.Id, $"{guidance.Question} → {guidance.FeedbackNote}"));
                }
            }
        }

        var signals = new List<GrowthSignal>();
        foreach (var group in failures.GroupBy(failure => (failure.Role, failure.Stage)))
        {
            var runIds = group.Select(failure => failure.RunId).Distinct().ToList();
            if (runIds.Count >= threshold)
            {
                var agent = team.FindByRole(group.Key.Role);
                signals.Add(new GrowthSignal(
                    $"{SignalKinds.RecurringFailure}:{group.Key.Role}@{group.Key.Stage}",
                    SignalKinds.RecurringFailure,
                    $"{agent?.Label ?? group.Key.Role} failed {group.Key.Stage} in {runIds.Count} runs",
                    group.Count(),
                    runIds,
                    group.Select(failure => failure.Example).Distinct().Take(MaxExamples).ToList(),
                    GrowthTargets.Agent,
                    agent?.Id ?? group.Key.Role));
            }
        }

        foreach (var group in reworks.GroupBy(rework => rework.Root))
        {
            if (group.Count() >= threshold)
            {
                signals.Add(new GrowthSignal(
                    $"{SignalKinds.UpstreamRework}:{group.Key}",
                    SignalKinds.UpstreamRework,
                    $"{group.Count()} findings traced back to {group.Key}",
                    group.Count(),
                    group.Select(rework => rework.RunId).Distinct().ToList(),
                    group.Select(rework => rework.Example).Distinct().Take(MaxExamples).ToList(),
                    GrowthTargets.Flow,
                    group.Key));
            }
        }

        if (corrections.Count > 0)
        {
            var teamLead = team.FindByRole(RoleKeys.TeamLead);
            signals.Add(new GrowthSignal(
                $"{SignalKinds.TeamLeadCorrection}:{RoleKeys.TeamLead}",
                SignalKinds.TeamLeadCorrection,
                $"The operator corrected {teamLead?.Label ?? "the Team Lead"} {corrections.Count} time(s)",
                corrections.Count,
                corrections.Select(correction => correction.RunId).Distinct().ToList(),
                corrections.Select(correction => correction.Example).Take(MaxExamples).ToList(),
                GrowthTargets.Agent,
                teamLead?.Id ?? RoleKeys.TeamLead));
        }

        return signals.OrderByDescending(signal => signal.Count).ThenBy(signal => signal.Key, StringComparer.Ordinal).ToList();
    }

    public async Task<AdoptionOutcome> AdoptionAsync(DbSession session, string signalKey, DateTimeOffset activatedAt, DateTimeOffset now)
    {
        var span = now - activatedAt;
        var before = (await FindAsync(session, activatedAt - span, activatedAt, threshold: 1)).FirstOrDefault(signal => signal.Key == signalKey);
        var since = (await FindAsync(session, activatedAt, null, threshold: 1)).FirstOrDefault(signal => signal.Key == signalKey);
        var runsSince = (await runs.ListAsync(session, new RunFilter(Limit: RecentRuns))).Count(run => run.CreatedAt >= activatedAt);
        return new AdoptionOutcome(before?.Count ?? 0, since?.Count ?? 0, runsSince);
    }
}
