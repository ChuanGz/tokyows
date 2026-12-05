using TokyoWS.Engine.Infra;
using TokyoWS.Engine.Kernel;
using TokyoWS.Engine.Modules.Evidence.Contract;
using TokyoWS.Runtime.Contract;

namespace TokyoWS.Engine.Modules.Evidence.Store;

internal sealed class EvidenceStore(TimeProvider clock) : IEvidence
{
    public async Task<IReadOnlyList<string>> AddAsync(DbSession session, string runId, string attemptId, string stageKey, IEnumerable<EvidenceItem> items)
    {
        var ids = new List<string>();
        foreach (var item in items)
        {
            var id = Ids.New("evd");
            ids.Add(id);
            await session.ExecuteAsync(
                "INSERT INTO evidence (id, run_id, attempt_id, stage_key, kind, title, content, producer, created_at) VALUES (@Id, @RunId, @AttemptId, @StageKey, @Kind, @Title, @Content, @Producer, @Now)",
                new { Id = id, RunId = runId, AttemptId = attemptId, StageKey = stageKey, item.Kind, item.Title, item.Content, item.Producer, Now = clock.GetUtcNow() });
        }

        return ids;
    }

    public async Task AddFindingsAsync(DbSession session, string runId, string attemptId, string stageKey, IEnumerable<Finding> findings, string disposition)
    {
        foreach (var finding in findings)
        {
            await session.ExecuteAsync(
                """
                INSERT INTO findings (id, run_id, attempt_id, stage_key, text, severity, blocking, root_stage, criterion, disposition, created_at)
                VALUES (@Id, @RunId, @AttemptId, @StageKey, @Text, @Severity, @Blocking, @RootStage, @Criterion, @Disposition, @Now)
                """,
                new
                {
                    Id = Ids.New("fnd"),
                    RunId = runId,
                    AttemptId = attemptId,
                    StageKey = stageKey,
                    finding.Text,
                    finding.Severity,
                    finding.Blocking,
                    RootStage = finding.RootStageKey,
                    finding.Criterion,
                    Disposition = disposition,
                    Now = clock.GetUtcNow(),
                });
        }
    }

    public Task<IReadOnlyList<EvidenceRecord>> ListAsync(DbSession session, string runId) =>
        session.QueryAsync(
            "SELECT * FROM evidence WHERE run_id = @RunId ORDER BY created_at, id",
            reader => new EvidenceRecord(
                reader.Required("id"),
                reader.Required("run_id"),
                reader.Required("attempt_id"),
                reader.Required("stage_key"),
                reader.Required("kind"),
                reader.Required("title"),
                reader.Required("content"),
                reader.Required("producer"),
                reader.Time("created_at")),
            new { RunId = runId });

    public Task<IReadOnlyList<FindingRecord>> FindingsAsync(DbSession session, string runId) =>
        session.QueryAsync(
            "SELECT * FROM findings WHERE run_id = @RunId ORDER BY created_at, id",
            reader => new FindingRecord(
                reader.Required("id"),
                reader.Required("run_id"),
                reader.Required("attempt_id"),
                reader.Required("stage_key"),
                reader.Required("text"),
                reader.Required("severity"),
                reader.Bool("blocking"),
                reader.Text("root_stage"),
                reader.Text("criterion"),
                reader.Required("disposition"),
                reader.Time("created_at")),
            new { RunId = runId });
}
