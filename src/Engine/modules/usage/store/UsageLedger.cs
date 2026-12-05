using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Usage.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Usage.Store;

internal sealed class UsageLedger(TimeProvider clock) : IUsage
{
    private const string NoStage = "Questions between Agents";

    public async Task RecordAsync(DbSession session, string runId, string? attemptId, string? stageKey, string agentLabel, IEnumerable<UsageRecord> records)
    {
        foreach (var record in records)
        {
            await session.ExecuteAsync(
                """
                INSERT OR IGNORE INTO usage_calls (call_ref, run_id, attempt_id, stage_key, agent_label, provider, model, effort, input_tokens, output_tokens, cache_read_tokens, cache_write_tokens, duration_ms, cost_usd, provenance, recorded_at)
                VALUES (@CallRef, @RunId, @AttemptId, @StageKey, @Agent, @Provider, @Model, @Effort, @Input, @Output, @CacheRead, @CacheWrite, @Duration, @Cost, @Provenance, @Now)
                """,
                new
                {
                    record.CallRef,
                    RunId = runId,
                    AttemptId = attemptId,
                    StageKey = stageKey,
                    Agent = agentLabel,
                    record.Provider,
                    record.Model,
                    record.Effort,
                    Input = record.InputTokens,
                    Output = record.OutputTokens,
                    CacheRead = record.CacheReadTokens,
                    CacheWrite = record.CacheWriteTokens,
                    Duration = record.DurationMs,
                    Cost = record.CostUsd is { } cost ? (double?)decimal.ToDouble(cost) : null,
                    Provenance = record.Provenance,
                    Now = clock.GetUtcNow(),
                });
        }
    }

    public async Task<UsageSummary> SummarizeAsync(DbSession session, string runId)
    {
        var rows = await session.QueryAsync(
            "SELECT agent_label, stage_key, attempt_id, input_tokens, output_tokens, cache_read_tokens, duration_ms, cost_usd FROM usage_calls WHERE run_id = @RunId",
            reader => new Row(
                reader.Required("agent_label"),
                reader.Text("stage_key") ?? NoStage,
                reader.Text("attempt_id") ?? NoStage,
                reader.NullableLong("input_tokens"),
                reader.NullableLong("output_tokens"),
                reader.NullableLong("cache_read_tokens"),
                reader.Number("duration_ms"),
                reader.NullableDecimal("cost_usd")),
            new { RunId = runId });

        return new UsageSummary(
            runId,
            Totals(rows),
            Group(rows, row => row.Agent),
            Group(rows, row => row.Stage),
            Group(rows, row => row.Attempt));
    }

    private static List<UsageGroup> Group(IReadOnlyList<Row> rows, Func<Row, string> key) =>
        rows.GroupBy(key).Select(group => new UsageGroup(group.Key, Totals(group.ToList()))).OrderBy(group => group.Key, StringComparer.Ordinal).ToList();

    private static UsageTotals Totals(IReadOnlyList<Row> rows) => new(
        rows.Count,
        rows.Sum(row => row.Input ?? 0),
        rows.Sum(row => row.Output ?? 0),
        rows.Sum(row => row.CacheRead ?? 0),
        rows.Sum(row => row.Duration),
        rows.Any(row => row.Cost is not null) ? rows.Sum(row => row.Cost ?? 0) : null,
        rows.Any(row => row.Input is null || row.Output is null),
        rows.Any(row => row.Cost is null));

    private sealed record Row(string Agent, string Stage, string Attempt, long? Input, long? Output, long? CacheRead, long Duration, decimal? Cost);
}
