using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Pool.Contract;
using TokyoWS.Engine.Modules.Selection.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Selection.Domain;

internal sealed class ModelRouter(IPool pool, IProviderPool providers, TimeProvider clock) : ISelection
{
    public static readonly TimeSpan QuotaBlock = TimeSpan.FromHours(1);

    public static readonly TimeSpan ProviderBlock = TimeSpan.FromMinutes(10);

    public async Task<SelectionChoice> SelectAsync(DbSession session, string runId, string attemptId, string goalKey, AgentProfileSnapshot pinned, CancellationToken cancellationToken)
    {
        if (pinned.Tier is null)
        {
            await SaveAsync(session, attemptId, runId, goalKey, pinned, null, pinned.Provider, "Pinned profile: no tier policy.");
            return new SelectionChoice(pinned, null);
        }

        var catalog = (await pool.CurrentAsync(session)).Catalog;
        int home = Tiers.Rank(pinned.Tier), min = Math.Max(0, Tiers.Rank(pinned.MinTier)), max = Tiers.Rank(pinned.MaxTier) is var top and >= 0 ? top : Tiers.All.Count - 1;
        var escalations = (int)(await session.ScalarAsync<long?>(
            "SELECT COUNT(*) FROM model_selections WHERE goal_key = @GoalKey AND outcome = @Outcome AND own_stage = 1",
            new { GoalKey = goalKey, Outcome = ExecutionOutcome.TechnicalFailure }) ?? 0);
        var target = Math.Clamp(home + escalations, min, max);

        var blocked = await BlockedScopesAsync(session);
        var availability = new Dictionary<string, ProviderStatus>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<string>();
        foreach (var rank in Order(target, min, max))
        {
            var tier = Tiers.All[rank];
            var candidates = new List<TierCandidate>();
            if (rank == home)
            {
                candidates.Add(new TierCandidate(pinned.Provider, pinned.Model, pinned.Effort));
            }

            candidates.AddRange(catalog.Tier(tier)?.Candidates ?? []);
            foreach (var candidate in candidates)
            {
                if (catalog.Check(candidate.Provider, candidate.Model, candidate.Effort) is { } notAllowed)
                {
                    skipped.Add(notAllowed);
                    continue;
                }

                if (blocked.TryGetValue(candidate.Scope, out var until))
                {
                    skipped.Add($"quota scope '{candidate.Scope}' is blocked until {until:HH:mm}");
                    continue;
                }

                if (!availability.TryGetValue(candidate.Provider, out var status))
                {
                    status = availability[candidate.Provider] = await providers.CheckAsync(candidate.Provider, cancellationToken);
                }

                if (!status.Available)
                {
                    skipped.Add(status.Reason ?? $"'{candidate.Provider}' is unavailable");
                    continue;
                }

                var reason = Reason(tier, rank, home, target, escalations, skipped);
                var chosen = pinned with { Provider = candidate.Provider, Model = candidate.Model, Effort = candidate.Effort };
                await SaveAsync(session, attemptId, runId, goalKey, chosen, tier, candidate.Scope, reason);
                return new SelectionChoice(chosen, null);
            }
        }

        var why = skipped.Count == 0 ? "no tier in its range lists a model" : string.Join("; ", skipped.Distinct());
        return new SelectionChoice(null, $"{OutcomeClassifier.NoModelPrefix} for {pinned.Label} within {Tiers.All[min]}–{Tiers.All[max]}: {why}.");
    }

    public async Task<ExecutionOutcome> RecordOutcomeAsync(DbSession session, string attemptId, string stageKey, AttemptResult result)
    {
        var outcome = OutcomeClassifier.Classify(result);
        var ownStage = outcome == ExecutionOutcome.TechnicalFailure && OutcomeClassifier.IsOwnStage(result, stageKey);
        await session.ExecuteAsync(
            "UPDATE model_selections SET outcome = @Outcome, own_stage = @OwnStage WHERE attempt_id = @AttemptId",
            new { AttemptId = attemptId, Outcome = outcome, OwnStage = ownStage });

        var scope = await session.ScalarAsync<string>("SELECT scope FROM model_selections WHERE attempt_id = @AttemptId", new { AttemptId = attemptId });
        var duration = outcome switch
        {
            ExecutionOutcome.QuotaExceeded => QuotaBlock,
            ExecutionOutcome.ProviderUnavailable => ProviderBlock,
            _ => (TimeSpan?)null,
        };

        if (scope is not null && duration is { } block)
        {
            await session.ExecuteAsync(
                "INSERT OR REPLACE INTO scope_blocks (scope, blocked_until, reason) VALUES (@Scope, @Until, @Reason)",
                new { Scope = scope, Until = clock.GetUtcNow() + block, Reason = Prose.Sentence(result.Summary) });
        }

        return outcome;
    }

    public Task<IReadOnlyList<ModelSelection>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync(
            "SELECT attempt_id, run_id, role_key, tier, provider, model, effort, scope, reason, outcome, created_at FROM model_selections WHERE run_id = @RunId ORDER BY created_at",
            Map,
            new { RunId = runId });

    internal static IEnumerable<int> Order(int target, int min, int max)
    {
        for (var rank = target; rank <= max; rank++)
        {
            yield return rank;
        }

        for (var rank = target - 1; rank >= min; rank--)
        {
            yield return rank;
        }
    }

    private static string Reason(string tier, int rank, int home, int target, int escalations, List<string> skipped)
    {
        var why = rank == home && escalations == 0 ? $"{tier}: the role's default tier"
            : rank == target && escalations > 0 ? $"{tier}: raised after {escalations} own-stage technical failure(s)"
            : $"{tier}: fallback from {Tiers.All[target]}";
        return skipped.Count == 0 ? $"{why}." : $"{why}; skipped {string.Join("; ", skipped.Distinct())}.";
    }

    private async Task<Dictionary<string, DateTimeOffset>> BlockedScopesAsync(DbSession session)
    {
        var now = clock.GetUtcNow();
        var rows = await session.QueryAsync("SELECT scope, blocked_until FROM scope_blocks", reader => (Scope: reader.Required("scope"), Until: reader.Time("blocked_until")));
        return rows.Where(row => row.Until > now).ToDictionary(row => row.Scope, row => row.Until, StringComparer.OrdinalIgnoreCase);
    }

    private Task<int> SaveAsync(DbSession session, string attemptId, string runId, string goalKey, AgentProfileSnapshot agent, string? tier, string scope, string reason) =>
        session.ExecuteAsync(
            """
            INSERT OR REPLACE INTO model_selections (attempt_id, run_id, goal_key, role_key, tier, provider, model, effort, scope, reason, created_at)
            VALUES (@AttemptId, @RunId, @GoalKey, @RoleKey, @Tier, @Provider, @Model, @Effort, @Scope, @Reason, @Now)
            """,
            new { AttemptId = attemptId, RunId = runId, GoalKey = goalKey, agent.RoleKey, Tier = tier, agent.Provider, agent.Model, agent.Effort, Scope = scope, Reason = reason, Now = clock.GetUtcNow() });

    private static ModelSelection Map(SqliteDataReader reader) => new(
        reader.Required("attempt_id"),
        reader.Required("run_id"),
        reader.Required("role_key"),
        reader.Text("tier"),
        reader.Required("provider"),
        reader.Required("model"),
        reader.Required("effort"),
        reader.Required("scope"),
        reader.Required("reason"),
        reader.Text("outcome") is { } outcome ? Enum.Parse<ExecutionOutcome>(outcome) : null,
        reader.Time("created_at"));
}
