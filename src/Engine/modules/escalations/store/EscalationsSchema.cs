using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Escalations.Store;

internal sealed class EscalationsSchema : ISchema
{
    public string ModuleName => "escalations";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS goal_attempts (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            goal_key TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            diagnosis_known INTEGER NOT NULL,
            trace TEXT NOT NULL,
            diagnosis TEXT,
            unresolved_question TEXT,
            created_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_goal_attempts_goal ON goal_attempts (goal_key, created_at);

        CREATE TABLE IF NOT EXISTS guidance_requests (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            goal_key TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            requester_label TEXT NOT NULL,
            requester_role TEXT NOT NULL,
            stage_number INTEGER NOT NULL,
            stage_name TEXT NOT NULL,
            goal TEXT NOT NULL,
            purpose TEXT NOT NULL,
            question TEXT NOT NULL,
            request_type TEXT NOT NULL,
            proposal TEXT,
            trace TEXT NOT NULL,
            diagnosis TEXT,
            trigger_reason TEXT NOT NULL,
            status TEXT NOT NULL,
            reply TEXT,
            advisor_label TEXT,
            feedback_verdict TEXT,
            feedback_note TEXT,
            feedback_by TEXT,
            created_at TEXT NOT NULL,
            answered_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_guidance_goal ON guidance_requests (goal_key, status);
        """;
}
