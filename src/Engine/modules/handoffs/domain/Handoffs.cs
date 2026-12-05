using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Handoffs.Contract;

namespace TokyoWS.Engine.Modules.Handoffs.Domain;

internal sealed class Handoffs(IEventBus events, IJobScheduler jobs, TimeProvider clock) : IHandoffs
{
    public const string AnswerJobKind = "question-answer";

    public async Task<HandoffRecord> RecordAsync(DbSession session, HandoffDraft draft)
    {
        var id = Ids.New("hof");
        await session.ExecuteAsync(
            """
            INSERT INTO handoffs (id, run_id, from_attempt_id, from_stage, to_stage, sender_label, recipient_label, goal, context, expected_output, open_questions, evidence_ids, created_at)
            VALUES (@Id, @RunId, @FromAttemptId, @FromStage, @ToStage, @SenderLabel, @RecipientLabel, @Goal, @Context, @ExpectedOutput, @OpenQuestions, @EvidenceIds, @Now)
            """,
            new
            {
                Id = id,
                draft.RunId,
                draft.FromAttemptId,
                draft.FromStage,
                draft.ToStage,
                draft.SenderLabel,
                draft.RecipientLabel,
                draft.Goal,
                draft.Context,
                draft.ExpectedOutput,
                OpenQuestions = EngineJson.Serialize(draft.OpenQuestions),
                EvidenceIds = EngineJson.Serialize(draft.EvidenceIds),
                Now = clock.GetUtcNow(),
            });
        await events.PublishAsync(session, new HandoffSent(draft.RunId, id, draft.FromStage, draft.ToStage, draft.SenderLabel, draft.RecipientLabel, draft.Goal));
        return (await session.SingleAsync("SELECT * FROM handoffs WHERE id = @Id", MapHandoff, new { Id = id }))!;
    }

    public Task<HandoffRecord?> LatestIntoAsync(DbSession session, string runId, string toStage) =>
        session.SingleAsync(
            "SELECT * FROM handoffs WHERE run_id = @RunId AND to_stage = @ToStage ORDER BY created_at DESC, id DESC LIMIT 1",
            MapHandoff,
            new { RunId = runId, ToStage = toStage });

    public Task<IReadOnlyList<HandoffRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM handoffs WHERE run_id = @RunId ORDER BY created_at, id", MapHandoff, new { RunId = runId });

    public async Task<QuestionRecord> AskAsync(DbSession session, QuestionDraft draft)
    {
        var id = Ids.New("qst");
        await session.ExecuteAsync(
            """
            INSERT INTO questions (id, run_id, attempt_id, stage_key, from_label, to_role, question, status, created_at)
            VALUES (@Id, @RunId, @AttemptId, @StageKey, @FromLabel, @ToRole, @Question, 'Pending', @Now)
            """,
            new { Id = id, draft.RunId, draft.AttemptId, draft.StageKey, draft.FromLabel, draft.ToRole, draft.Question, Now = clock.GetUtcNow() });
        await jobs.EnqueueAsync(session, draft.RunId, AnswerJobKind, id);
        await events.PublishAsync(session, new QuestionAsked(draft.RunId, id, draft.AttemptId, draft.FromLabel, draft.ToRole, draft.Question));
        return (await GetQuestionAsync(session, id))!;
    }

    public Task<IReadOnlyList<QuestionRecord>> QuestionsAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM questions WHERE run_id = @RunId ORDER BY created_at, id", MapQuestion, new { RunId = runId });

    public Task<IReadOnlyList<QuestionRecord>> QuestionsForAttemptAsync(DbSession session, string attemptId) =>
        session.QueryAsync("SELECT * FROM questions WHERE attempt_id = @AttemptId ORDER BY created_at, id", MapQuestion, new { AttemptId = attemptId });

    internal static Task<QuestionRecord?> GetQuestionAsync(DbSession session, string questionId) =>
        session.SingleAsync("SELECT * FROM questions WHERE id = @Id", MapQuestion, new { Id = questionId });

    internal async Task RecordAnswerAsync(DbSession session, string questionId, string toLabel, string answer, bool resolved, string? blocker)
    {
        var question = await GetQuestionAsync(session, questionId) ?? throw new InvalidOperationException($"Question '{questionId}' was not found.");
        await session.ExecuteAsync(
            "UPDATE questions SET to_label = @ToLabel, answer = @Answer, blocker = @Blocker, status = @Status, answered_at = @Now WHERE id = @Id",
            new { Id = questionId, ToLabel = toLabel, Answer = answer, Blocker = blocker, Status = resolved ? QuestionStatus.Answered : QuestionStatus.Unresolved, Now = clock.GetUtcNow() });

        if (resolved)
        {
            await events.PublishAsync(session, new QuestionAnswered(question.RunId, questionId, question.AttemptId, question.FromLabel, toLabel, answer));
        }
        else
        {
            await events.PublishAsync(session, new ConflictUnresolved(question.RunId, questionId, question.AttemptId, question.StageKey, question.FromLabel, toLabel, question.Question, blocker ?? answer));
        }
    }

    private static HandoffRecord MapHandoff(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("from_attempt_id"),
        reader.Required("from_stage"),
        reader.Required("to_stage"),
        reader.Required("sender_label"),
        reader.Required("recipient_label"),
        reader.Required("goal"),
        reader.Required("context"),
        reader.Required("expected_output"),
        EngineJson.Deserialize<List<string>>(reader.Text("open_questions")) ?? [],
        EngineJson.Deserialize<List<string>>(reader.Text("evidence_ids")) ?? [],
        reader.Time("created_at"));

    private static QuestionRecord MapQuestion(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("attempt_id"),
        reader.Required("stage_key"),
        reader.Required("from_label"),
        reader.Required("to_role"),
        reader.Text("to_label"),
        reader.Required("question"),
        reader.Text("answer"),
        reader.Text("blocker"),
        reader.Enum<QuestionStatus>("status"),
        reader.Time("created_at"),
        reader.NullableTime("answered_at"));
}
