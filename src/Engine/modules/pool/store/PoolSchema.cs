using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Pool.Store;

internal sealed class PoolSchema : ISchema
{
    public string ModuleName => "pool";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS pool_versions (
            version INTEGER PRIMARY KEY,
            created_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            catalog_json TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS quota_snapshots (
            provider TEXT NOT NULL,
            captured_at TEXT NOT NULL,
            five_hour_json TEXT,
            weekly_json TEXT,
            provenance TEXT NOT NULL,
            detail TEXT,
            PRIMARY KEY (provider, captured_at)
        );
        """;
}
