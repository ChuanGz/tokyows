import type { StageDefinition } from "../../../engine-client/types";
import { Tag } from "../../../ui/controls";
import { humanize } from "../../../ui/format";

export function StageCard({ stage, ownerOf }: { stage: StageDefinition; ownerOf: (role: string) => string }) {
  const owners = stage.ownerRole
    ? ownerOf(stage.ownerRole)
    : Object.entries(stage.assignments)
        .map(([area, role]) => `${ownerOf(role)} (${area})`)
        .join(" + ");

  return (
    <article className="card">
      <div className="spread">
        <h3>{stage.label}</h3>
        <div className="row">
          <Tag tone="neutral">{humanize(stage.outputKind)}</Tag>
          {stage.needsWorkspace && <Tag tone="neutral">Working copy</Tag>}
          {stage.gateAfter && <Tag tone="warning">Approval required</Tag>}
        </div>
      </div>
      <dl className="flow-facts">
        <dt>Owner</dt>
        <dd>{owners}</dd>
        <dt>Goal</dt>
        <dd>{stage.goal}</dd>
        <dt>Why it matters</dt>
        <dd>{stage.purpose}</dd>
        <dt>Expected output</dt>
        <dd>{stage.expectedOutput}</dd>
        <dt>Can send work back to</dt>
        <dd>{stage.reworkTargets.length === 0 ? "—" : stage.reworkTargets.map(humanize).join(", ")}</dd>
      </dl>
      <style>{`
        .flow-facts { display: grid; grid-template-columns: 10rem 1fr; gap: 0.25rem 0.75rem; margin: 0.5rem 0 0; font-size: 0.875rem; }
        .flow-facts dt { color: var(--text-secondary); }
        .flow-facts dd { margin: 0; }
      `}</style>
    </article>
  );
}
