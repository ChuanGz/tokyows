using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Work.Store;

internal sealed class WorkSchema : ISchema
{
    public string ModuleName => "work";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS refinement_runs (
            id TEXT PRIMARY KEY,
            source TEXT NOT NULL,
            issue_key TEXT NOT NULL,
            model TEXT NOT NULL,
            effort TEXT NOT NULL,
            state TEXT NOT NULL,
            verdict TEXT,
            report_json TEXT,
            research_json TEXT,
            error TEXT,
            usage_json TEXT,
            duration_ms INTEGER,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_refinement_runs_issue ON refinement_runs (issue_key, created_at);

        CREATE TABLE IF NOT EXISTS drop_plans (
            sprint_id TEXT PRIMARY KEY,
            revision INTEGER NOT NULL,
            updated_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            entries_json TEXT NOT NULL
        );
        """;
}
