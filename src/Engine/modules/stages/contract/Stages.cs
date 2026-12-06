using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Stages.Contract;

public enum AttemptState
{
    Queued,
    Running,
    Completed,
    Failed,
    NeedsDecision,
    Errored,
    Discarded,
}

public static class Triggers
{
    public const string Start = "start";
    public const string Advance = "advance";
    public const string Retry = "retry";
    public const string Guidance = "guidance";
    public const string Decision = "decision";
    public const string Resume = "resume";

    public const string Rework = "rework";

    public const string Revision = "revision";
}

public sealed record AttemptRecord(
    string Id,
    string RunId,
    string StageKey,
    int StageNumber,
    string StageName,
    int Round,
    string? Area,
    string RoleKey,
    string AgentLabel,
    string GoalKey,
    string Trigger,
    string? Note,
    AttemptState State,
    string? Summary,
    AttemptResult? Result,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt);

public sealed record StageReport(string FileName, string StagePrefix, string Content, DateTimeOffset UpdatedAt);

public sealed record AgentActivity(string AgentLabel, string RoleKey, string RunId, string StageKey, int StageNumber, string StageName, string? Area, AttemptState State, string? Summary, DateTimeOffset UpdatedAt);

public interface IStages
{
    Task<IReadOnlyList<AttemptRecord>> AttemptsAsync(DbSession session, string runId);

    Task<AttemptRecord?> GetAttemptAsync(DbSession session, string attemptId);

    Task<IReadOnlyList<AgentActivity>> ActivityAsync(DbSession session);
}

public sealed record StageEntered(string RunId, string StageKey, int StageNumber, string StageName, int Round, string Trigger, string Reason) : IEngineEvent
{
    public string Type => "stages.entered";
}

public sealed record AttemptQueued(string RunId, string AttemptId, string StageKey, int StageNumber, string StageName, string AgentLabel, string? Area, string Trigger) : IEngineEvent
{
    public string Type => "stages.attempt-queued";
}

public sealed record AttemptStarted(string RunId, string AttemptId, string StageKey, string StageName, string AgentLabel, string? Area) : IEngineEvent
{
    public string Type => "stages.attempt-started";
}

public sealed record AttemptFinished(string RunId, string AttemptId, string StageKey, string StageName, string AgentLabel, string? Area, AttemptStatus Status, string Summary) : IEngineEvent
{
    public string Type => "stages.attempt-finished";
}

public sealed record ReworkRequested(string RunId, string FromStage, string TargetStage, string Reason, int CauseCount, string RaisedBy) : IEngineEvent
{
    public string Type => "stages.rework-requested";
}
