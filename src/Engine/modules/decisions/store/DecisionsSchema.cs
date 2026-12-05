using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Decisions.Store;

internal sealed class DecisionsSchema : ISchema
{
    public string ModuleName => "decisions";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS decisions (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            stage_number INTEGER NOT NULL,
            kind TEXT NOT NULL,
            question TEXT NOT NULL,
            recommendation TEXT NOT NULL,
            reason TEXT NOT NULL,
            consequence TEXT NOT NULL,
            options TEXT NOT NULL,
            waiting_work TEXT NOT NULL,
            requested_by TEXT NOT NULL,
            status TEXT NOT NULL,
            choice TEXT,
            note TEXT,
            decided_by TEXT,
            created_at TEXT NOT NULL,
            decided_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_decisions_run ON decisions (run_id, status);
        """;
}
