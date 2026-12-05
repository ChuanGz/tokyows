using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Lessons.Store;

internal sealed class LessonsSchema : ISchema
{
    public string ModuleName => "lessons";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS lessons (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            work_label TEXT NOT NULL,
            stage_key TEXT NOT NULL,
            kind TEXT NOT NULL,
            situation TEXT NOT NULL,
            lesson TEXT NOT NULL,
            reason TEXT NOT NULL,
            source_id TEXT NOT NULL,
            recorded_by TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS ux_lessons_source ON lessons (source_id);
        CREATE INDEX IF NOT EXISTS ix_lessons_stage ON lessons (stage_key, created_at);
        """;
}
