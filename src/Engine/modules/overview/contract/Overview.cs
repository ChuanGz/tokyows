using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Modules.Alerts.Contract;
using TokyoWS.Engine.Modules.Runs.Contract;
using TokyoWS.Engine.Modules.Stages.Contract;

namespace TokyoWS.Engine.Modules.Overview.Contract;

public enum UrgentKind
{
    Alert,
    Decision,
    Approval,
    Completion,
    Blocked,
}

public sealed record UrgentItem(UrgentKind Kind, AlertKind? AlertKind, string RunId, string WorkLabel, string Title, string Detail, string? TargetId, long Revision, DateTimeOffset Since);

public sealed record RunCard(string RunId, string WorkLabel, RunState State, string? StageKey, int? StageNumber, string? StateReason, long Revision, DateTimeOffset UpdatedAt);

public sealed record StageColumn(string StageKey, int Number, string Name, string OwnerLabel, IReadOnlyList<RunCard> Runs);

public sealed record OverviewSnapshot(
    IReadOnlyList<UrgentItem> Urgent,
    IReadOnlyList<StageColumn> Stages,
    IReadOnlyList<AgentActivity> Agents,
    IReadOnlyList<RunCard> RecentlyFinished,
    DateTimeOffset GeneratedAt);

public interface IOverview
{
    Task<OverviewSnapshot> GetAsync(DbSession session);
}

public sealed record BenchmarkCategoryMetrics(
    string Category,
    int Runs,
    int DoneRuns,
    int BlockedRuns,
    int TotalReworks,
    long TotalTokens,
    decimal TotalCostUsd,
    double AvgDurationSeconds);

public sealed record BenchmarkSummary(
    int TotalRuns,
    IReadOnlyList<BenchmarkCategoryMetrics> ByCategory,
    DateTimeOffset GeneratedAt);
