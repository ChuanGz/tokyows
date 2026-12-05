using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Growth.Store;

internal sealed class GrowthSchema : ISchema
{
    public string ModuleName => "growth";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS growth_proposals (
            id TEXT PRIMARY KEY,
            target_kind TEXT NOT NULL,
            target_id TEXT NOT NULL,
            base_version INTEGER NOT NULL,
            title TEXT NOT NULL,
            evidence TEXT NOT NULL,
            signal_key TEXT,
            change_json TEXT NOT NULL,
            rubric_json TEXT NOT NULL,
            status TEXT NOT NULL,
            evaluation_json TEXT,
            approved_by TEXT,
            approved_at TEXT,
            predecessor_version INTEGER,
            activated_version INTEGER,
            activated_at TEXT,
            rolled_back_at TEXT,
            note TEXT,
            revision INTEGER NOT NULL,
            created_by TEXT NOT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_growth_proposals_status ON growth_proposals (status, created_at);
        """;
}
