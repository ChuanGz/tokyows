using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Crew.Store;

internal sealed class AgentsSchema : ISchema
{
    public string ModuleName => "agents";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS team_versions (
            version INTEGER PRIMARY KEY,
            created_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            notes TEXT,
            agents_json TEXT NOT NULL
        );
        """;
}
