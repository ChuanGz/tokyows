using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Escalations.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Escalations.Domain;

internal sealed class Escalations(IEventBus events, IJobScheduler jobs, TimeProvider clock) : IEscalations
{
    public const string JobKind = "guidance";

    public async Task<GoalStatus> RecordFailureAsync(DbSession session, string runId, string stageKey, string goalKey, string attemptId, AttemptResult result)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO goal_attempts (id, run_id, stage_key, goal_key, attempt_id, diagnosis_known, trace, diagnosis, unresolved_question, created_at)
            VALUES (@Id, @RunId, @StageKey, @GoalKey, @AttemptId, @Known, @Trace, @Diagnosis, @Question, @Now)
            """,
            new
            {
                Id = Ids.New("goal"),
                RunId = runId,
                StageKey = stageKey,
                GoalKey = goalKey,
                AttemptId = attemptId,
                Known = result.Diagnosis?.Known ?? false,
                Trace = EngineJson.Serialize(result.Trace),
                Diagnosis = EngineJson.Serialize(result.Diagnosis),
                Question = result.UnresolvedQuestion,
                Now = clock.GetUtcNow(),
            });
        return await StatusAsync(session, goalKey);
    }

    public async Task<GoalStatus> StatusAsync(DbSession session, string goalKey)
    {
        var failures = await session.ScalarAsync<long>("SELECT COUNT(*) FROM goal_attempts WHERE goal_key = @GoalKey", new { GoalKey = goalKey });
        var latest = await LatestAnsweredAsync(session, goalKey);
        var sinceGuidance = latest is null
            ? failures
            : await session.ScalarAsync<long>("SELECT COUNT(*) FROM goal_attempts WHERE goal_key = @GoalKey AND created_at > @Since", new { GoalKey = goalKey, Since = latest.AnsweredAt });
        var pending = await session.ScalarAsync<long>("SELECT COUNT(*) FROM guidance_requests WHERE goal_key = @GoalKey AND status = 'Pending'", new { GoalKey = goalKey });
        return new GoalStatus((int)failures, (int)sinceGuidance, latest is not null, pending > 0);
    }

    public async Task<GuidanceRecord> RequestGuidanceAsync(DbSession session, GuidanceDraft draft)
    {
        var pending = await session.SingleAsync("SELECT * FROM guidance_requests WHERE goal_key = @GoalKey AND status = 'Pending'", Map, new { draft.GoalKey });
        if (pending is not null)
        {
            return pending;
        }

        var id = Ids.New("gdn");
        await session.ExecuteAsync(
            """
            INSERT INTO guidance_requests (id, run_id, stage_key, goal_key, attempt_id, requester_label, requester_role, stage_number, stage_name, goal, purpose, question, request_type, proposal, trace, diagnosis, trigger_reason, status, created_at)
            VALUES (@Id, @RunId, @StageKey, @GoalKey, @AttemptId, @RequesterLabel, @RequesterRole, @StageNumber, @StageName, @Goal, @Purpose, @Question, @RequestType, @Proposal, @Trace, @Diagnosis, @Trigger, 'Pending', @Now)
            """,
            new
            {
                Id = id,
                draft.RunId,
                draft.StageKey,
                draft.GoalKey,
                draft.AttemptId,
                draft.RequesterLabel,
                draft.RequesterRole,
                draft.StageNumber,
                draft.StageName,
                draft.Goal,
                draft.Purpose,
                draft.Question,
                draft.RequestType,
                draft.Proposal,
                Trace = EngineJson.Serialize(draft.Trace),
                Diagnosis = EngineJson.Serialize(draft.Diagnosis),
                draft.Trigger,
                Now = clock.GetUtcNow(),
            });

        await jobs.EnqueueAsync(session, draft.RunId, JobKind, id);
        await events.PublishAsync(session, new GuidanceRequested(draft.RunId, id, draft.RequesterLabel, draft.StageNumber, draft.StageName, draft.Goal, draft.Question, draft.RequestType, draft.Trigger));
        return (await GetAsync(session, id))!;
    }

    public Task<GuidanceRecord?> GetAsync(DbSession session, string guidanceId) =>
        session.SingleAsync("SELECT * FROM guidance_requests WHERE id = @Id", Map, new { Id = guidanceId });

    public Task<IReadOnlyList<GuidanceRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM guidance_requests WHERE run_id = @RunId ORDER BY created_at", Map, new { RunId = runId });

    public Task<GuidanceRecord?> LatestAnsweredAsync(DbSession session, string goalKey) =>
        session.SingleAsync(
            "SELECT * FROM guidance_requests WHERE goal_key = @GoalKey AND status <> 'Pending' ORDER BY answered_at DESC LIMIT 1",
            Map,
            new { GoalKey = goalKey });

    public async Task<GuidanceRecord> RecordFeedbackAsync(DbSession session, string guidanceId, string verdict, string? note, string actorLabel)
    {
        var record = await GetAsync(session, guidanceId) ?? throw new InvalidOperationException($"Guidance '{guidanceId}' was not found.");
        await session.ExecuteAsync(
            "UPDATE guidance_requests SET feedback_verdict = @Verdict, feedback_note = @Note, feedback_by = @Actor WHERE id = @Id",
            new { Id = guidanceId, Verdict = verdict, Note = note, Actor = actorLabel });
        await events.PublishAsync(session, new AdviceFeedbackRecorded(record.RunId, guidanceId, verdict, note, actorLabel));
        return (await GetAsync(session, guidanceId))!;
    }

    internal async Task CompleteAsync(DbSession session, string guidanceId, GuidanceReply reply, string advisorLabel, bool available)
    {
        var record = await GetAsync(session, guidanceId) ?? throw new InvalidOperationException($"Guidance '{guidanceId}' was not found.");
        await session.ExecuteAsync(
            "UPDATE guidance_requests SET status = @Status, reply = @Reply, advisor_label = @Advisor, answered_at = @Now WHERE id = @Id",
            new { Id = guidanceId, Status = available ? GuidanceStatus.Answered : GuidanceStatus.Unavailable, Reply = EngineJson.Serialize(reply), Advisor = advisorLabel, Now = clock.GetUtcNow() });
        await events.PublishAsync(session, new GuidanceAnswered(record.RunId, guidanceId, record.StageKey, record.GoalKey, advisorLabel, available, reply.RecommendedNextStep, reply.Rationale));
    }

    private static GuidanceRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("stage_key"),
        reader.Required("goal_key"),
        reader.Required("attempt_id"),
        reader.Required("requester_label"),
        reader.Required("requester_role"),
        (int)reader.Number("stage_number"),
        reader.Required("stage_name"),
        reader.Required("goal"),
        reader.Required("purpose"),
        reader.Required("question"),
        reader.Enum<RequestType>("request_type"),
        reader.Text("proposal"),
        EngineJson.Deserialize<List<TraceStep>>(reader.Text("trace")) ?? [],
        EngineJson.Deserialize<Diagnosis>(reader.Text("diagnosis")),
        reader.Required("trigger_reason"),
        reader.Enum<GuidanceStatus>("status"),
        EngineJson.Deserialize<GuidanceReply>(reader.Text("reply")),
        reader.Text("advisor_label"),
        reader.Text("feedback_verdict"),
        reader.Text("feedback_note"),
        reader.Text("feedback_by"),
        reader.Time("created_at"),
        reader.NullableTime("answered_at"));
}
