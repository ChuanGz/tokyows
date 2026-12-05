using TokyoWS.Engine.Infra;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Evidence.Contract;

public sealed record EvidenceRecord(string Id, string RunId, string AttemptId, string StageKey, string Kind, string Title, string Content, string Producer, DateTimeOffset CreatedAt);

public sealed record FindingRecord(
    string Id,
    string RunId,
    string AttemptId,
    string StageKey,
    string Text,
    string Severity,
    bool Blocking,
    string? RootStage,
    string? Criterion,
    string Disposition,
    DateTimeOffset CreatedAt);

public interface IEvidence
{
    Task<IReadOnlyList<string>> AddAsync(DbSession session, string runId, string attemptId, string stageKey, IEnumerable<EvidenceItem> items);

    Task AddFindingsAsync(DbSession session, string runId, string attemptId, string stageKey, IEnumerable<Finding> findings, string disposition);

    Task<IReadOnlyList<EvidenceRecord>> ListAsync(DbSession session, string runId);

    Task<IReadOnlyList<FindingRecord>> FindingsAsync(DbSession session, string runId);
}
