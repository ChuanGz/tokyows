using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Notifications.Store;

internal sealed class NotificationsSchema : ISchema
{
    public string ModuleName => "notifications";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS notifications (
            id TEXT PRIMARY KEY,
            run_id TEXT NOT NULL,
            channel TEXT NOT NULL,
            subject TEXT NOT NULL,
            markdown TEXT NOT NULL,
            status TEXT NOT NULL,
            message_id TEXT,
            error TEXT,
            created_at TEXT NOT NULL,
            sent_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_notifications_run ON notifications (run_id, created_at);
        """;
}
