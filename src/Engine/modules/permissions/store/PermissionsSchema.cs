using TokyoWS.Engine.Infra;

namespace TokyoWS.Engine.Modules.Permissions.Store;

internal sealed class PermissionsSchema : ISchema
{
    public string ModuleName => "permissions";

    public string Sql => """
        CREATE TABLE IF NOT EXISTS permission_grants (
            id TEXT PRIMARY KEY,
            run_id TEXT NULL,
            attempt_id TEXT NULL,
            role_key TEXT NOT NULL,
            agent_label TEXT NOT NULL,
            kind TEXT NOT NULL,
            value TEXT NOT NULL,
            reason TEXT NOT NULL,
            scope TEXT NOT NULL,
            status TEXT NOT NULL,
            requested_by TEXT NOT NULL,
            requested_at TEXT NOT NULL,
            decided_by TEXT NULL,
            decided_at TEXT NULL,
            decision_note TEXT NULL,
            revoked_by TEXT NULL,
            revoked_at TEXT NULL,
            revoke_reason TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_permission_grants_role ON permission_grants (role_key, status);
        CREATE INDEX IF NOT EXISTS ix_permission_grants_run ON permission_grants (run_id, status);
        CREATE TABLE IF NOT EXISTS permission_audit (
            sequence INTEGER PRIMARY KEY AUTOINCREMENT,
            permission_id TEXT NOT NULL,
            action TEXT NOT NULL,
            actor TEXT NOT NULL,
            detail TEXT NOT NULL,
            at TEXT NOT NULL,
            previous_hash TEXT NOT NULL,
            hash TEXT NOT NULL
        );
        CREATE TRIGGER IF NOT EXISTS tr_permission_audit_no_update BEFORE UPDATE ON permission_audit
        BEGIN SELECT RAISE(ABORT, 'permission_audit is append-only'); END;
        CREATE TRIGGER IF NOT EXISTS tr_permission_audit_no_delete BEFORE DELETE ON permission_audit
        BEGIN SELECT RAISE(ABORT, 'permission_audit is append-only'); END;
        """;
}
