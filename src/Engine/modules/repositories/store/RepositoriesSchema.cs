using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Repositories.Store;

internal sealed class RepositoriesSchema : ISchema
{
    public string ModuleName => "repositories";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS work_item_repositories (
            source TEXT NOT NULL,
            work_key TEXT NOT NULL,
            repository_key TEXT NOT NULL,
            origin TEXT NOT NULL,
            reason TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            PRIMARY KEY (source, work_key)
        );
        """;
}
