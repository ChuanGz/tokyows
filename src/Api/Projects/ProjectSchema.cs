using TokyoWS.Engine.Infra;

namespace TokyoWS.Api.Projects;

internal sealed class ProjectSchema : ISchema
{
    public string ModuleName => "project";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS project (
            id INTEGER PRIMARY KEY CHECK (id = 1),
            key TEXT NOT NULL,
            name TEXT NOT NULL,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS project_settings (
            name TEXT PRIMARY KEY,
            value TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS project_repositories (
            key TEXT PRIMARY KEY,
            path TEXT NOT NULL,
            default_branch TEXT,
            direct INTEGER NOT NULL DEFAULT 1,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS project_integrations (
            name TEXT PRIMARY KEY,
            enabled INTEGER NOT NULL,
            settings TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS team_lead_documents (
            name TEXT PRIMARY KEY,
            content TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        """;
}
