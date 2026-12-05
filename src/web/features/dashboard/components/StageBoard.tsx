import { runStateLabel, runStateTone } from "../../../engine-client/labels";
import type { OverviewSnapshot } from "../../../engine-client/types";
import { Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

export function StageBoard({ stages }: { stages: OverviewSnapshot["stages"] }) {
  return (
    <div className="board">
      {stages.map((stage) => (
        <div key={stage.stageKey} className="board-column">
          <div className="board-head">
            <span className="strong">
              {stage.number} · {stage.name}
            </span>
            <span className="muted small">{stage.ownerLabel}</span>
          </div>
          {stage.runs.length === 0 && <p className="muted small">No work here.</p>}
          {stage.runs.map((run) => (
            <a key={run.runId} className="card board-card" href={`#/runs/${run.runId}`}>
              <span className="strong small">{run.workLabel}</span>
              <Tag tone={runStateTone[run.state]}>{runStateLabel[run.state]}</Tag>
              <span className="muted small">{timeAgo(run.updatedAt)}</span>
            </a>
          ))}
        </div>
      ))}
      <style>{`
        .board { display: grid; grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); gap: 0.75rem; }
        .board-column { background: var(--surface-2); border-radius: 10px; padding: 0.75rem; min-height: 8rem; display: grid; gap: 0.5rem; align-content: start; }
        .board-head { display: grid; }
        .board-card { display: grid; gap: 0.35rem; text-decoration: none; color: inherit; padding: 0.65rem; justify-items: start; }
        .board-card:hover { border-color: var(--border-strong); }
      `}</style>
    </div>
  );
}
