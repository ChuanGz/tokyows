using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Decisions.Contract;

public enum DecisionStatus
{
    Pending,
    Decided,
}

public sealed record DecisionRecord(
    string Id,
    string RunId,
    string AttemptId,
    string StageKey,
    int StageNumber,
    DecisionKind Kind,
    string Question,
    string Recommendation,
    string Reason,
    string Consequence,
    IReadOnlyList<string> Options,
    string WaitingWork,
    string RequestedBy,
    DecisionStatus Status,
    string? Choice,
    string? Note,
    string? DecidedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt);

public sealed record DecisionDraft(string RunId, string AttemptId, string StageKey, int StageNumber, DecisionRequest Request, string WaitingWork, string RequestedBy);

public interface IDecisions
{
    Task<DecisionRecord> RequestAsync(DbSession session, DecisionDraft draft);

    Task<DecisionRecord?> GetAsync(DbSession session, string decisionId);

    Task<IReadOnlyList<DecisionRecord>> ForRunAsync(DbSession session, string runId);

    Task<IReadOnlyList<DecisionRecord>> PendingAsync(DbSession session);

    Task<DecisionRecord> DecideAsync(DbSession session, string decisionId, string choice, string? note, string actorLabel);
}

public sealed record DecisionRequested(string RunId, string DecisionId, string StageKey, int StageNumber, string Question, string Recommendation, string Consequence, string WaitingWork, string RequestedBy) : IEngineEvent
{
    public string Type => "decisions.requested";
}

public sealed record DecisionMade(string RunId, string DecisionId, string StageKey, string Choice, string? Note, string ActorLabel) : IEngineEvent
{
    public string Type => "decisions.made";
}
