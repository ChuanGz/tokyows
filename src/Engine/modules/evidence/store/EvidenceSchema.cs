using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Evidence.Store;

internal sealed class EvidenceSchema : ISchema
{
    public string ModuleName => "evidence";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS evidence (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            kind TEXT NOT NULL,
            title TEXT NOT NULL,
            content TEXT NOT NULL,
            producer TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_evidence_run ON evidence (run_id, created_at);

        CREATE TABLE IF NOT EXISTS findings (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            text TEXT NOT NULL,
            severity TEXT NOT NULL,
            blocking INTEGER NOT NULL,
            root_stage TEXT,
            criterion TEXT,
            disposition TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_findings_run ON findings (run_id, created_at);
        """;
}
