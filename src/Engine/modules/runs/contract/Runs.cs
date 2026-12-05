using TokyoWS.Connectors.Contract;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Runs.Contract;

public enum RunState
{
    Queued,
    Running,
    AwaitingApproval,
    AwaitingDecision,
    AwaitingCompletionConfirmation,
    Blocked,
    Failed,
    Cancelled,
    Done,
}

public static class RunStates
{
    public static bool IsFinal(RunState state) => state is RunState.Done or RunState.Cancelled or RunState.Failed;

    public static bool IsWaitingForHuman(RunState state) =>
    state is RunState.AwaitingApproval or RunState.AwaitingDecision or RunState.AwaitingCompletionConfirmation or RunState.Blocked;
}

public sealed record RunRecord(
    string Id,
    WorkItem WorkItem,
    string RepositoryKey,
    string? WorkspacePath,
    string? WorkspaceBase,
    string FlowVersion,
    string TeamVersion,
    RunState State,
    string? StageKey,
    int? StageNumber,
    string? StateReason,
    long Revision,
    string StartedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt)
{
    public string WorkLabel => $"{WorkItem.Reference.Key}: {WorkItem.Title}";
}

public sealed record NewRun(string Id, WorkItem WorkItem, string RepositoryKey, string? WorkspacePath, string? WorkspaceBase, string FlowVersion, string TeamVersion, string StartedBy);

public sealed record RunFilter(RunState? State = null, int Limit = 50);

public interface IRuns
{
    Task<RunRecord> CreateAsync(DbSession session, NewRun run);

    Task<RunRecord?> GetAsync(DbSession session, string runId);

    Task<IReadOnlyList<RunRecord>> ListAsync(DbSession session, RunFilter filter);

    Task<RunRecord> ChangeStateAsync(DbSession session, string runId, RunState state, string? stageKey, int? stageNumber, string reason, string actorLabel);

    Task<RunRecord> BumpRevisionAsync(DbSession session, string runId);

    Task<string?> FindReceiptAsync(DbSession session, string requestId, string command, string inputHash);

    Task SaveReceiptAsync(DbSession session, string requestId, string command, string inputHash, string resultJson);
}

public sealed record RunStarted(string RunId, string WorkKey, string WorkTitle, string StartedBy) : IEngineEvent
{
    public string Type => "runs.started";
}

public sealed record RunStateChanged(string RunId, RunState From, RunState To, string? StageKey, int? StageNumber, string Reason, string ActorLabel) : IEngineEvent
{
    public string Type => "runs.state-changed";
}

public sealed record RunResumeRequested(string RunId, string ActorLabel, string Reason) : IEngineEvent
{
    public string Type => "runs.resume-requested";
}
