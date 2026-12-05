import { engine } from "../../../engine-client/client";
import { usePolling } from "../../../engine-client/usePolling";
import { Details, Empty, Notice, Pre, Tag } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";

export function EvidenceList({ runId }: { runId: string }) {
  const evidence = usePolling(() => engine.evidence(runId), runId, 10000);

  if (evidence.error) return <Notice tone="critical">{evidence.error}</Notice>;
  if (!evidence.data) return <p className="muted">Loading…</p>;
  if (evidence.data.length === 0) return <Empty>No evidence yet.</Empty>;

  return (
    <div className="stack">
      {[...evidence.data].reverse().map((item) => (
        <Details
          key={item.id}
          summary={
            <span className="row" style={{ display: "inline-flex" }}>
              <Tag tone="neutral">{item.kind}</Tag>
              {item.title}
              <span className="muted small">
                {humanize(item.stageKey)} · {item.producer} · {timeAgo(item.createdAt)}
              </span>
            </span>
          }
        >
          <Pre>{item.content}</Pre>
        </Details>
      ))}
    </div>
  );
}
