import { alertKindLabel, urgentKindLabel, urgentKindTone } from "../../../engine-client/labels";
import type { UrgentItem } from "../../../engine-client/types";
import { Empty, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

export function UrgentList({ items }: { items: UrgentItem[] }) {
  if (items.length === 0) {
    return <Empty>No alerts, decisions, or approvals are waiting.</Empty>;
  }

  return (
    <ul className="urgent-list">
      {items.map((item) => (
        <li key={`${item.kind}-${item.targetId ?? item.runId}`} className={`card urgent urgent-${item.kind.toLowerCase()}`}>
          <div className="spread">
            <div className="row">
              <Tag tone={urgentKindTone[item.kind]}>{item.alertKind ? alertKindLabel[item.alertKind] : urgentKindLabel[item.kind]}</Tag>
              <a className="strong" href={`#/runs/${item.runId}`}>
                {item.workLabel}
              </a>
            </div>
            <span className="muted small">{timeAgo(item.since)}</span>
          </div>
          <h3 style={{ marginTop: "0.5rem" }}>{item.title}</h3>
          <p className="small" style={{ margin: 0 }}>
            {item.detail}
          </p>
          <a className="small" href={`#/runs/${item.runId}`}>
            Open the run to act →
          </a>
        </li>
      ))}
      <style>{`
        .urgent-list { list-style: none; padding: 0; margin: 0; display: grid; gap: 0.6rem; }
        .urgent { border-left: 4px solid var(--status-warning); }
        .urgent-alert { border-left-color: var(--status-serious); }
        .urgent-blocked { border-left-color: var(--status-critical); }
        .urgent-completion { border-left-color: var(--status-good); }
      `}</style>
    </ul>
  );
}
