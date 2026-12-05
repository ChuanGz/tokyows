using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Usage.Store;

internal sealed class UsageSchema : ISchema
{
    public string ModuleName => "usage";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS usage_calls (
            call_ref TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            attempt_id TEXT,
            stage_key TEXT,
            agent_label TEXT NOT NULL,
            provider TEXT NOT NULL,
            model TEXT NOT NULL,
            effort TEXT,
            input_tokens INTEGER,
            output_tokens INTEGER,
            cache_read_tokens INTEGER,
            cache_write_tokens INTEGER,
            duration_ms INTEGER NOT NULL,
            cost_usd REAL,
            provenance TEXT NOT NULL,
            recorded_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_usage_run ON usage_calls (run_id);
        """;
}
