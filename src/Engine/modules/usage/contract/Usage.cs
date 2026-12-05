using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Usage.Contract;

public sealed record UsageTotals(
    int Calls,
    long InputTokens,
    long OutputTokens,
    long CacheReadTokens,
    long DurationMs,
    decimal? CostUsd,
    bool TokensPartial,
    bool CostPartial);

public sealed record UsageGroup(string Key, UsageTotals Totals);

public sealed record UsageSummary(string RunId, UsageTotals Total, IReadOnlyList<UsageGroup> ByAgent, IReadOnlyList<UsageGroup> ByStage, IReadOnlyList<UsageGroup> ByAttempt);

public interface IUsage
{
    Task RecordAsync(DbSession session, string runId, string? attemptId, string? stageKey, string agentLabel, IEnumerable<UsageRecord> records);

    Task<UsageSummary> SummarizeAsync(DbSession session, string runId);
}
