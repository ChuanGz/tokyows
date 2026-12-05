using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Skills.Store;

internal sealed class SkillsSchema : ISchema
{
    public string ModuleName => "skills";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS skill_versions (
            skill_id TEXT NOT NULL,
            version INTEGER NOT NULL,
            created_at TEXT NOT NULL,
            actor TEXT NOT NULL,
            notes TEXT,
            instructions TEXT NOT NULL,
            rolled_back_from INTEGER,
            PRIMARY KEY (skill_id, version)
        );

        CREATE TABLE IF NOT EXISTS run_skill_pins (
            run_id TEXT NOT NULL,
            skill_id TEXT NOT NULL,
            version INTEGER NOT NULL,
            PRIMARY KEY (run_id, skill_id)
        );
        """;
}
