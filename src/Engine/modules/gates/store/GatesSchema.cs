using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Gates.Store;

internal sealed class GatesSchema : ISchema
{
    public string ModuleName => "gates";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS gates (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            gate_key TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            attempt_id TEXT NOT NULL,
            status TEXT NOT NULL,
            summary TEXT NOT NULL,
            opened_at TEXT NOT NULL,
            decided_by TEXT,
            decided_at TEXT,
            reason TEXT,
            rework_target TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_gates_run ON gates (run_id, status);
        """;
}
