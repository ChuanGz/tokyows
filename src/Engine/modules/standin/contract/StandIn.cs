using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.StandIn.Contract;

public enum StandInStatus
{
    Pending,
    Applied,
    Advice,
    Failed,
}

public sealed record StandInRecord(
    string Id,
    string RunId,
    string SubjectKind,
    string SubjectId,
    StandInStatus Status,
    string? Direction,
    string? Choice,
    string? Rationale,
    IReadOnlyList<string> Sources,
    string? Confidence,
    bool NeedsOperator,
    string? OperatorQuestion,
    string? Outcome,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt);

public interface IStandIn
{
    bool Enabled { get; }

    string Label { get; }

    Task<IReadOnlyList<StandInRecord>> ForRunAsync(DbSession session, string runId);

    Task<IReadOnlyList<StandInRecord>> RecentAsync(DbSession session, int limit);
}
