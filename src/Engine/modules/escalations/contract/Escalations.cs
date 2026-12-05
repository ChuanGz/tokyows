using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Escalations.Contract;

public enum GuidanceStatus
{
    Pending,
    Answered,
    Unavailable,
}

public static class GuidanceTriggers
{
    public const string FailureThreshold = "failure-threshold";
    public const string NoDiagnosis = "no-diagnosis";
}

public sealed record GoalStatus(int Failures, int FailuresSinceGuidance, bool GuidanceGiven, bool GuidancePending);

public sealed record GuidanceDraft(
    string RunId,
    string StageKey,
    string GoalKey,
    string AttemptId,
    string RequesterLabel,
    string RequesterRole,
    int StageNumber,
    string StageName,
    string Goal,
    string Purpose,
    string Question,
    RequestType RequestType,
    string? Proposal,
    IReadOnlyList<TraceStep> Trace,
    Diagnosis? Diagnosis,
    string Trigger);

public sealed record GuidanceRecord(
    string Id,
    string RunId,
    string StageKey,
    string GoalKey,
    string AttemptId,
    string RequesterLabel,
    string RequesterRole,
    int StageNumber,
    string StageName,
    string Goal,
    string Purpose,
    string Question,
    RequestType RequestType,
    string? Proposal,
    IReadOnlyList<TraceStep> Trace,
    Diagnosis? Diagnosis,
    string Trigger,
    GuidanceStatus Status,
    GuidanceReply? Reply,
    string? AdvisorLabel,
    string? FeedbackVerdict,
    string? FeedbackNote,
    string? FeedbackBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt);

public interface IEscalations
{
    Task<GoalStatus> RecordFailureAsync(DbSession session, string runId, string stageKey, string goalKey, string attemptId, AttemptResult result);

    Task<GoalStatus> StatusAsync(DbSession session, string goalKey);

    Task<GuidanceRecord> RequestGuidanceAsync(DbSession session, GuidanceDraft draft);

    Task<GuidanceRecord?> GetAsync(DbSession session, string guidanceId);

    Task<IReadOnlyList<GuidanceRecord>> ForRunAsync(DbSession session, string runId);

    Task<GuidanceRecord?> LatestAnsweredAsync(DbSession session, string goalKey);

    Task<GuidanceRecord> RecordFeedbackAsync(DbSession session, string guidanceId, string verdict, string? note, string actorLabel);
}

public sealed record GuidanceRequested(string RunId, string GuidanceId, string RequesterLabel, int StageNumber, string StageName, string Goal, string Question, RequestType RequestType, string Trigger) : IEngineEvent
{
    public string Type => "escalations.requested";
}

public sealed record GuidanceAnswered(string RunId, string GuidanceId, string StageKey, string GoalKey, string AdvisorLabel, bool Available, string RecommendedNextStep, string Rationale) : IEngineEvent
{
    public string Type => "escalations.answered";
}

public sealed record AdviceFeedbackRecorded(string RunId, string GuidanceId, string Verdict, string? Note, string ActorLabel) : IEngineEvent
{
    public string Type => "escalations.feedback-recorded";
}
