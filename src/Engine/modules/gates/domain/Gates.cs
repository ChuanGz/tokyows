using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Gates.Contract;

namespace TokyoWS.Engine.Modules.Gates.Domain;

internal sealed class Gates(IEventBus events, TimeProvider clock) : IGates
{
    public async Task<GateRecord> OpenAsync(DbSession session, string runId, string gateKey, string stageKey, string attemptId, string summary)
    {
        var id = Ids.New("gate");
        await session.ExecuteAsync(
            "INSERT INTO gates (id, run_id, gate_key, stage_key, attempt_id, status, summary, opened_at) VALUES (@Id, @RunId, @GateKey, @StageKey, @AttemptId, 'Open', @Summary, @Now)",
            new { Id = id, RunId = runId, GateKey = gateKey, StageKey = stageKey, AttemptId = attemptId, Summary = summary, Now = clock.GetUtcNow() });
        await events.PublishAsync(session, new GateOpened(runId, id, gateKey, stageKey, attemptId, summary));
        return (await GetAsync(session, id))!;
    }

    public Task<GateRecord?> GetAsync(DbSession session, string gateId) =>
        session.SingleAsync("SELECT * FROM gates WHERE id = @Id", Map, new { Id = gateId });

    public Task<IReadOnlyList<GateRecord>> OpenAsync(DbSession session) =>
        session.QueryAsync("SELECT * FROM gates WHERE status = 'Open' ORDER BY opened_at", Map);

    public Task<IReadOnlyList<GateRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM gates WHERE run_id = @RunId ORDER BY opened_at", Map, new { RunId = runId });

    public async Task<GateRecord> DecideAsync(DbSession session, string gateId, bool approved, string actorLabel, string? reason, string? reworkTarget)
    {
        var gate = await GetAsync(session, gateId) ?? throw new InvalidOperationException($"Gate '{gateId}' was not found.");
        if (gate.Status != GateStatus.Open)
        {
            throw new InvalidOperationException($"Gate '{gateId}' is already {gate.Status}.");
        }

        await session.ExecuteAsync(
            "UPDATE gates SET status = @Status, decided_by = @Actor, decided_at = @Now, reason = @Reason, rework_target = @Target WHERE id = @Id",
            new { Id = gateId, Status = approved ? GateStatus.Approved : GateStatus.Rejected, Actor = actorLabel, Now = clock.GetUtcNow(), Reason = reason, Target = reworkTarget });
        await events.PublishAsync(session, new GateDecided(gate.RunId, gate.Id, gate.GateKey, gate.StageKey, gate.AttemptId, approved, actorLabel, reason, reworkTarget));
        return (await GetAsync(session, gateId))!;
    }

    private static GateRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("gate_key"),
        reader.Required("stage_key"),
        reader.Required("attempt_id"),
        reader.Enum<GateStatus>("status"),
        reader.Required("summary"),
        reader.Time("opened_at"),
        reader.Text("decided_by"),
        reader.NullableTime("decided_at"),
        reader.Text("reason"),
        reader.Text("rework_target"));
}
