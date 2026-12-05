using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Runs.Store;

internal sealed class RunsSchema : ISchema
{
    public string ModuleName => "runs";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS runs (
            id TEXT PRIMARY KEY,
            work_source TEXT NOT NULL,
            work_key TEXT NOT NULL,
            work_item TEXT NOT NULL,
            repository_key TEXT NOT NULL,
            workspace_path TEXT,
            workspace_base TEXT,
            flow_version TEXT NOT NULL,
            team_version TEXT NOT NULL,
            state TEXT NOT NULL,
            stage_key TEXT,
            stage_number INTEGER,
            state_reason TEXT,
            revision INTEGER NOT NULL,
            started_by TEXT NOT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            completed_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_runs_state ON runs (state, created_at);
        """;
}
