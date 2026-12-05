import type { AttemptRecord, RunRecord, StageDefinition } from "../../../engine-client/types";

export function StageProgress({ stages, run, attempts }: { stages: StageDefinition[]; run: RunRecord; attempts: AttemptRecord[] }) {
  const currentIndex = stages.findIndex((stage) => stage.key === run.stageKey);
  const done = run.state === "Done";

  return (
    <ol className="progress" aria-label="Stages">
      {stages.map((stage, index) => {
        const rounds = new Set(attempts.filter((attempt) => attempt.stageKey === stage.key).map((attempt) => attempt.round)).size;
        const status = done || index < currentIndex ? "past" : index === currentIndex ? "current" : "ahead";
        return (
          <li key={stage.key} className={`progress-step progress-${status}`} aria-current={status === "current" ? "step" : undefined}>
            <span className="progress-dot" aria-hidden="true">
              {status === "past" ? "✓" : stage.number}
            </span>
            <span>
              <span className="strong">{stage.name}</span>
              {rounds > 1 && <span className="muted small"> · {rounds} rounds</span>}
              {stage.gateAfter && <span className="muted small"> · your approval</span>}
            </span>
          </li>
        );
      })}
      <li className={`progress-step ${done ? "progress-past" : "progress-ahead"}`}>
        <span className="progress-dot" aria-hidden="true">
          {done ? "✓" : "★"}
        </span>
        <span className="strong">Done</span>
      </li>
      <style>{`
        .progress { list-style: none; display: flex; flex-wrap: wrap; gap: 0.5rem; padding: 0; margin: 1rem 0 0.5rem; }
        .progress-step { display: flex; align-items: center; gap: 0.45rem; padding: 0.35rem 0.75rem 0.35rem 0.4rem; border-radius: 999px; background: var(--surface-1); border: 1px solid var(--border); font-size: 0.875rem; }
        .progress-dot { display: inline-grid; place-items: center; width: 1.5rem; height: 1.5rem; border-radius: 50%; font-size: 0.75rem; font-weight: 700; background: var(--surface-2); }
        .progress-past .progress-dot { background: var(--status-good); color: #fff; }
        .progress-current { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent); }
        .progress-current .progress-dot { background: var(--accent); color: var(--accent-text); }
        .progress-ahead { color: var(--text-secondary); }
      `}</style>
    </ol>
  );
}
