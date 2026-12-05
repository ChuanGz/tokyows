using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Flows.Store;

internal sealed class FlowsSchema : ISchema
{
    public string ModuleName => "flows";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS flow_versions (
            version TEXT PRIMARY KEY,
            flow_key TEXT NOT NULL,
            definition TEXT NOT NULL,
            recorded_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS flow_revisions (
            revision INTEGER PRIMARY KEY,
            version TEXT NOT NULL REFERENCES flow_versions (version),
            created_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            notes TEXT,
            rolled_back_from INTEGER
        );
        """;
}
