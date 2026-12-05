using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Handoffs.Store;

internal sealed class HandoffsSchema : ISchema
{
    public string ModuleName => "handoffs";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS handoffs (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            from_attempt_id TEXT NOT NULL,
            from_stage TEXT NOT NULL,
            to_stage TEXT NOT NULL,
            sender_label TEXT NOT NULL,
            recipient_label TEXT NOT NULL,
            goal TEXT NOT NULL,
            context TEXT NOT NULL,
            expected_output TEXT NOT NULL,
            open_questions TEXT NOT NULL,
            evidence_ids TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_handoffs_run ON handoffs (run_id, to_stage, created_at);

        CREATE TABLE IF NOT EXISTS questions (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            from_label TEXT NOT NULL,
            to_role TEXT NOT NULL,
            to_label TEXT,
            question TEXT NOT NULL,
            answer TEXT,
            blocker TEXT,
            status TEXT NOT NULL,
            created_at TEXT NOT NULL,
            answered_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_questions_attempt ON questions (attempt_id);
        """;
}
