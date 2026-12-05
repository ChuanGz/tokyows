using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Decisions.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Decisions.Domain;

internal sealed class Decisions(IEventBus events, TimeProvider clock) : IDecisions
{
    public async Task<DecisionRecord> RequestAsync(DbSession session, DecisionDraft draft)
    {
        var id = Ids.New("dec");
        var request = draft.Request;
        await session.ExecuteAsync(
            """
            INSERT INTO decisions (id, run_id, attempt_id, stage_key, stage_number, kind, question, recommendation, reason, consequence, options, waiting_work, requested_by, status, created_at)
            VALUES (@Id, @RunId, @AttemptId, @StageKey, @StageNumber, @Kind, @Question, @Recommendation, @Reason, @Consequence, @Options, @WaitingWork, @RequestedBy, 'Pending', @Now)
            """,
            new
            {
                Id = id,
                draft.RunId,
                draft.AttemptId,
                draft.StageKey,
                draft.StageNumber,
                request.Kind,
                request.Question,
                request.Recommendation,
                request.Reason,
                request.Consequence,
                Options = EngineJson.Serialize(request.Options),
                draft.WaitingWork,
                draft.RequestedBy,
                Now = clock.GetUtcNow(),
            });

        await events.PublishAsync(session, new DecisionRequested(draft.RunId, id, draft.StageKey, draft.StageNumber, request.Question, request.Recommendation, request.Consequence, draft.WaitingWork, draft.RequestedBy));
        return (await GetAsync(session, id))!;
    }

    public Task<DecisionRecord?> GetAsync(DbSession session, string decisionId) =>
        session.SingleAsync("SELECT * FROM decisions WHERE id = @Id", Map, new { Id = decisionId });

    public Task<IReadOnlyList<DecisionRecord>> PendingAsync(DbSession session) =>
        session.QueryAsync("SELECT * FROM decisions WHERE status = 'Pending' ORDER BY created_at", Map);

    public Task<IReadOnlyList<DecisionRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM decisions WHERE run_id = @RunId ORDER BY created_at", Map, new { RunId = runId });

    public async Task<DecisionRecord> DecideAsync(DbSession session, string decisionId, string choice, string? note, string actorLabel)
    {
        var decision = await GetAsync(session, decisionId) ?? throw new InvalidOperationException($"Decision '{decisionId}' was not found.");
        if (decision.Status != DecisionStatus.Pending)
        {
            throw new InvalidOperationException($"Decision '{decisionId}' was already made.");
        }

        await session.ExecuteAsync(
            "UPDATE decisions SET status = 'Decided', choice = @Choice, note = @Note, decided_by = @Actor, decided_at = @Now WHERE id = @Id",
            new { Id = decisionId, Choice = choice, Note = note, Actor = actorLabel, Now = clock.GetUtcNow() });
        await events.PublishAsync(session, new DecisionMade(decision.RunId, decisionId, decision.StageKey, choice, note, actorLabel));
        return (await GetAsync(session, decisionId))!;
    }

    private static DecisionRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("attempt_id"),
        reader.Required("stage_key"),
        (int)reader.Number("stage_number"),
        reader.Enum<DecisionKind>("kind"),
        reader.Required("question"),
        reader.Required("recommendation"),
        reader.Required("reason"),
        reader.Required("consequence"),
        EngineJson.Deserialize<List<string>>(reader.Text("options")) ?? [],
        reader.Required("waiting_work"),
        reader.Required("requested_by"),
        reader.Enum<DecisionStatus>("status"),
        reader.Text("choice"),
        reader.Text("note"),
        reader.Text("decided_by"),
        reader.Time("created_at"),
        reader.NullableTime("decided_at"));
}
