using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Alerts.Store;

internal sealed class AlertsSchema : ISchema
{
    public string ModuleName => "alerts";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS alerts (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            cause_key TEXT NOT NULL,
            kind TEXT NOT NULL,
            title TEXT NOT NULL,
            parties TEXT NOT NULL,
            work_item TEXT NOT NULL,
            root_stage TEXT,
            evidence TEXT NOT NULL,
            impact TEXT NOT NULL,
            action_needed TEXT NOT NULL,
            status TEXT NOT NULL,
            occurrences INTEGER NOT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            resolved_by TEXT,
            note TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_alerts_open ON alerts (status, created_at);
        CREATE UNIQUE INDEX IF NOT EXISTS ux_alerts_open_cause ON alerts (cause_key) WHERE status = 'Open';

        CREATE TABLE IF NOT EXISTS upstream_causes (
            run_id TEXT NOT NULL,
            work_key TEXT NOT NULL,
            root_stage TEXT NOT NULL,
            count INTEGER NOT NULL,
            updated_at TEXT NOT NULL,
            PRIMARY KEY (run_id, root_stage)
        );
        """;
}
