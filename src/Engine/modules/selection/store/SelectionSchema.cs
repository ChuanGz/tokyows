using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Selection.Store;

internal sealed class SelectionSchema : ISchema
{
    public string ModuleName => "selection";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS model_selections (
            attempt_id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            goal_key TEXT NOT NULL,
            role_key TEXT NOT NULL,
            tier TEXT,
            provider TEXT NOT NULL,
            model TEXT NOT NULL,
            effort TEXT NOT NULL,
            scope TEXT NOT NULL,
            reason TEXT NOT NULL,
            outcome TEXT,
            own_stage INTEGER,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_model_selections_goal ON model_selections (goal_key);
        CREATE INDEX IF NOT EXISTS ix_model_selections_run ON model_selections (run_id);

        CREATE TABLE IF NOT EXISTS scope_blocks (
            scope TEXT PRIMARY KEY,
            blocked_until TEXT NOT NULL,
            reason TEXT NOT NULL
        );
        """;
}
