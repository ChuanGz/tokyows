using Microsoft.Data.Sqlite;
using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Alerts.Contract;

namespace TokyoWS.Engine.Modules.Alerts.Domain;

internal sealed class Alerts(IEventBus events, TimeProvider clock) : IAlerts
{
    public async Task<AlertRecord> RaiseAsync(DbSession session, AlertDraft draft)
    {
        var now = clock.GetUtcNow();
        var existing = await session.SingleAsync(
            "SELECT * FROM alerts WHERE cause_key = @CauseKey AND status = 'Open'",
            Map,
            new { draft.CauseKey });

        if (existing is not null)
        {
            await session.ExecuteAsync(
                "UPDATE alerts SET occurrences = occurrences + 1, evidence = @Evidence, updated_at = @Now WHERE id = @Id",
                new { existing.Id, draft.Evidence, Now = now });
            await events.PublishAsync(session, new AlertRepeated(draft.RunId, existing.Id, existing.Occurrences + 1, draft.Evidence));
            return (await GetAsync(session, existing.Id))!;
        }

        var id = Ids.New("alr");
        await session.ExecuteAsync(
            """
            INSERT INTO alerts (id, run_id, cause_key, kind, title, parties, work_item, root_stage, evidence, impact, action_needed, status, occurrences, created_at, updated_at)
            VALUES (@Id, @RunId, @CauseKey, @Kind, @Title, @Parties, @WorkItem, @RootStage, @Evidence, @Impact, @ActionNeeded, 'Open', 1, @Now, @Now)
            """,
            new { Id = id, draft.RunId, draft.CauseKey, draft.Kind, draft.Title, draft.Parties, draft.WorkItem, draft.RootStage, draft.Evidence, draft.Impact, draft.ActionNeeded, Now = now });
        await events.PublishAsync(session, new AlertRaised(draft.RunId, id, draft.Kind, draft.Title, draft.Parties, draft.RootStage, draft.Impact, draft.ActionNeeded, draft.Evidence));
        return (await GetAsync(session, id))!;
    }

    public async Task<UpstreamCount> CountUpstreamCauseAsync(DbSession session, string runId, string workKey, string rootStage, int threshold)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO upstream_causes (run_id, work_key, root_stage, count, updated_at) VALUES (@RunId, @WorkKey, @RootStage, 1, @Now)
            ON CONFLICT (run_id, root_stage) DO UPDATE SET count = count + 1, updated_at = @Now
            """,
            new { RunId = runId, WorkKey = workKey, RootStage = rootStage, Now = clock.GetUtcNow() });
        var count = await session.ScalarAsync<long>("SELECT count FROM upstream_causes WHERE run_id = @RunId AND root_stage = @RootStage", new { RunId = runId, RootStage = rootStage });
        return new UpstreamCount((int)count, count >= threshold);
    }

    public Task<AlertRecord?> GetAsync(DbSession session, string alertId) =>
        session.SingleAsync("SELECT * FROM alerts WHERE id = @Id", Map, new { Id = alertId });

    public Task<IReadOnlyList<AlertRecord>> OpenAsync(DbSession session) =>
        session.QueryAsync("SELECT * FROM alerts WHERE status = 'Open' ORDER BY created_at", Map);

    public Task<IReadOnlyList<AlertRecord>> ForRunAsync(DbSession session, string runId) =>
        session.QueryAsync("SELECT * FROM alerts WHERE run_id = @RunId ORDER BY created_at", Map, new { RunId = runId });

    public async Task<AlertRecord> ResolveAsync(DbSession session, string alertId, string actorLabel, string? note)
    {
        var alert = await GetAsync(session, alertId) ?? throw new InvalidOperationException($"Alert '{alertId}' was not found.");
        if (alert.Status == AlertStatus.Resolved)
        {
            return alert;
        }

        await session.ExecuteAsync(
            "UPDATE alerts SET status = 'Resolved', resolved_by = @Actor, note = @Note, updated_at = @Now WHERE id = @Id",
            new { Id = alertId, Actor = actorLabel, Note = note, Now = clock.GetUtcNow() });
        await events.PublishAsync(session, new AlertResolved(alert.RunId, alertId, actorLabel, note));
        return (await GetAsync(session, alertId))!;
    }

    public async Task ResolveOpenAsync(DbSession session, string runId, IReadOnlyCollection<AlertKind> kinds, string actorLabel, string note)
    {
        foreach (var alert in (await ForRunAsync(session, runId)).Where(alert => alert.Status == AlertStatus.Open && kinds.Contains(alert.Kind)))
        {
            await ResolveAsync(session, alert.Id, actorLabel, note);
        }
    }

    private static AlertRecord Map(SqliteDataReader reader) => new(
        reader.Required("id"),
        reader.Required("run_id"),
        reader.Required("cause_key"),
        reader.Enum<AlertKind>("kind"),
        reader.Required("title"),
        reader.Required("parties"),
        reader.Required("work_item"),
        reader.Text("root_stage"),
        reader.Required("evidence"),
        reader.Required("impact"),
        reader.Required("action_needed"),
        reader.Enum<AlertStatus>("status"),
        (int)reader.Number("occurrences"),
        reader.Time("created_at"),
        reader.Time("updated_at"),
        reader.Text("resolved_by"),
        reader.Text("note"));
}
