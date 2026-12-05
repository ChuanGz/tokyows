using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Connections.Store;

internal sealed class ConnectionsSchema : ISchema
{
    public string ModuleName => "connections";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS connection_versions (
            version INTEGER PRIMARY KEY,
            created_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            notes TEXT,
            profile_json TEXT NOT NULL
        );
        """;
}
