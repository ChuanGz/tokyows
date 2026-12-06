using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Stages.Store;

internal sealed class StagesSchema : ISchema
{
    public string ModuleName => "stages";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS stage_entries (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            round INTEGER NOT NULL,
            trigger_kind TEXT NOT NULL,
            reason TEXT NOT NULL,
            created_at TEXT NOT NULL,
            UNIQUE (run_id, stage_key, round)
        );

        CREATE TABLE IF NOT EXISTS stage_attempts (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            stage_number INTEGER NOT NULL,
            stage_name TEXT NOT NULL,
            round INTEGER NOT NULL,
            area TEXT,
            role_key TEXT NOT NULL,
            agent_label TEXT NOT NULL,
            goal_key TEXT NOT NULL,
            trigger_kind TEXT NOT NULL,
            note TEXT,
            state TEXT NOT NULL,
            summary TEXT,
            result TEXT,
            created_at TEXT NOT NULL,
            started_at TEXT,
            finished_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_stage_attempts_run ON stage_attempts (run_id, stage_key, round);
        CREATE INDEX IF NOT EXISTS ix_stage_attempts_goal ON stage_attempts (goal_key);
        CREATE INDEX IF NOT EXISTS ix_stage_attempts_agent ON stage_attempts (agent_label, created_at);

        CREATE TABLE IF NOT EXISTS stage_reports (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            work_key TEXT NOT NULL,
            prefix TEXT NOT NULL,
            sequence INTEGER NOT NULL,
            name TEXT NOT NULL,
            content TEXT NOT NULL,
            created_at TEXT NOT NULL,
            UNIQUE (work_key, prefix, sequence)
        );
        """;
}
