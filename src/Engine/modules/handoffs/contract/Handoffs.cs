using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;

namespace TokyoWS.Engine.Modules.Handoffs.Contract;

public sealed record HandoffRecord(
    string Id,
    string RunId,
    string FromAttemptId,
    string FromStage,
    string ToStage,
    string SenderLabel,
    string RecipientLabel,
    string Goal,
    string Context,
    string ExpectedOutput,
    IReadOnlyList<string> OpenQuestions,
    IReadOnlyList<string> EvidenceIds,
    DateTimeOffset CreatedAt);

public sealed record HandoffDraft(
    string RunId,
    string FromAttemptId,
    string FromStage,
    string ToStage,
    string SenderLabel,
    string RecipientLabel,
    string Goal,
    string Context,
    string ExpectedOutput,
    IReadOnlyList<string> OpenQuestions,
    IReadOnlyList<string> EvidenceIds);

public enum QuestionStatus
{
    Pending,
    Answered,
    Unresolved,
}

public sealed record QuestionRecord(
    string Id,
    string RunId,
    string AttemptId,
    string StageKey,
    string FromLabel,
    string ToRole,
    string? ToLabel,
    string Question,
    string? Answer,
    string? Blocker,
    QuestionStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt);

public sealed record QuestionDraft(string RunId, string AttemptId, string StageKey, string FromLabel, string ToRole, string Question);

public interface IHandoffs
{
    Task<HandoffRecord> RecordAsync(DbSession session, HandoffDraft draft);

    Task<HandoffRecord?> LatestIntoAsync(DbSession session, string runId, string toStage);

    Task<IReadOnlyList<HandoffRecord>> ForRunAsync(DbSession session, string runId);

    Task<QuestionRecord> AskAsync(DbSession session, QuestionDraft draft);

    Task<IReadOnlyList<QuestionRecord>> QuestionsAsync(DbSession session, string runId);

    Task<IReadOnlyList<QuestionRecord>> QuestionsForAttemptAsync(DbSession session, string attemptId);
}

public sealed record HandoffSent(string RunId, string HandoffId, string FromStage, string ToStage, string SenderLabel, string RecipientLabel, string Goal) : IEngineEvent
{
    public string Type => "handoffs.sent";
}

public sealed record QuestionAsked(string RunId, string QuestionId, string AttemptId, string FromLabel, string ToRole, string Question) : IEngineEvent
{
    public string Type => "handoffs.question-asked";
}

public sealed record QuestionAnswered(string RunId, string QuestionId, string AttemptId, string FromLabel, string ToLabel, string Answer) : IEngineEvent
{
    public string Type => "handoffs.question-answered";
}

public sealed record ConflictUnresolved(string RunId, string QuestionId, string AttemptId, string StageKey, string FromLabel, string ToLabel, string Question, string Blocker) : IEngineEvent
{
    public string Type => "handoffs.conflict-unresolved";
}

public interface IHandoffContext
{
    Task<(IReadOnlyList<TokyoWS.Runtime.Contract.ContextSection> Sections, string? WorkspacePath)> ForQuestionAsync(DbSession session, string runId);
}
