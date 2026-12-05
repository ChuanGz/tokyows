using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.StandIn.Store;

internal sealed class StandInSchema : ISchema
{
    public string ModuleName => "standin";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS standin_answers (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            subject_kind TEXT NOT NULL,
            subject_id TEXT NOT NULL,
            status TEXT NOT NULL,
            direction TEXT,
            choice TEXT,
            rationale TEXT,
            sources_json TEXT NOT NULL DEFAULT '[]',
            confidence TEXT,
            needs_real_nhta INTEGER NOT NULL DEFAULT 0,
            why_real_nhta TEXT,
            outcome TEXT,
            error TEXT,
            created_at TEXT NOT NULL,
            answered_at TEXT
        );
        CREATE UNIQUE INDEX IF NOT EXISTS ux_standin_subject ON standin_answers (subject_kind, subject_id);
        CREATE INDEX IF NOT EXISTS ix_standin_run ON standin_answers (run_id, created_at);
        """;
}
