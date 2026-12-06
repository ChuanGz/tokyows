import { useState } from "react";
import { engine } from "../../../engine-client/client";
import type { PermissionRecord, PermissionScope } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Empty, Notice, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

const tone = { Pending: "warning", Granted: "good", Rejected: "critical", Revoked: "neutral" } as const;

export function PermissionsPanel({ runId, onChanged }: { runId: string; onChanged: () => void }) {
  const view = usePolling(() => engine.permissions(runId), runId, 10000);
  const [message, setMessage] = useState<string | null>(null);

  async function act(change: Promise<{ message: string }>) {
    try {
      setMessage((await change).message);
    } catch (error) {
      setMessage(error instanceof Error ? error.message : "The change failed.");
    }
    view.refresh();
    onChanged();
  }

  if (view.error) return <Notice tone="critical">{view.error}</Notice>;
  if (!view.data) return <p className="muted">Loading…</p>;
  if (view.data.length === 0) return <Empty>No agent has asked for a permission in this run, and no project-wide grant applies.</Empty>;

  return (
    <div className="stack">
      {message && <Notice tone="neutral">{message}</Notice>}
      {view.data.map((permission) => (
        <Permission
          key={permission.id}
          permission={permission}
          onDecide={(grant, scope) => void act(engine.decidePermission(permission.id, grant, scope, null))}
          onRevoke={() => void act(engine.revokePermission(permission.id, null))}
        />
      ))}
    </div>
  );
}

function Permission({ permission, onDecide, onRevoke }: { permission: PermissionRecord; onDecide: (grant: boolean, scope: PermissionScope) => void; onRevoke: () => void }) {
  return (
    <article className="card attempt">
      <div className="spread">
        <span>
          <span className="strong">{permission.agentLabel}</span>
          <span className="muted small">
            {" "}
            · {permission.kind} for {permission.roleKey} · {timeAgo(permission.requestedAt)}
          </span>
        </span>
        <div className="row">
          <Tag tone="info">{permission.scope}</Tag>
          <Tag tone={tone[permission.status]}>{permission.status}</Tag>
        </div>
      </div>
      <p>
        <code>{permission.value}</code>
      </p>
      <p className="small">{permission.reason}</p>
      {permission.decidedBy && (
        <p className="small muted">
          {permission.status === "Rejected" ? "Rejected" : "Decided"} by {permission.decidedBy}
          {permission.decisionNote ? `: ${permission.decisionNote}` : ""}
        </p>
      )}
      {permission.revokedBy && (
        <p className="small muted">
          Revoked by {permission.revokedBy}: {permission.revokeReason}
        </p>
      )}
      {permission.status === "Pending" && (
        <div className="row">
          <Button variant="primary" onClick={() => { onDecide(true, "run"); }}>
            Grant for this run
          </Button>
          <Button onClick={() => { onDecide(true, "project"); }}>Grant for the project</Button>
          <Button variant="danger" onClick={() => { onDecide(false, "run"); }}>
            Reject
          </Button>
        </div>
      )}
      {permission.status === "Granted" && (
        <div className="row">
          <Button variant="danger" onClick={onRevoke}>
            Revoke
          </Button>
        </div>
      )}
    </article>
  );
}
