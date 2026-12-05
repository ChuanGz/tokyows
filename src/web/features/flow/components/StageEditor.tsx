import type { StageDefinition } from "../../../engine-client/types";
import { Button, Details } from "../../../ui/controls";
import { humanize } from "../../../ui/format";

const outputKinds = ["Analysis", "Design", "Implementation", "Verification", "Review"];
const textFields = ["goal", "purpose", "expectedOutput"] as const;

export interface StageEditorProps {
  stage: StageDefinition;
  index: number;
  stages: StageDefinition[];
  roles: string[];
  ownerOf: (role: string) => string;
  onChange: (change: Partial<StageDefinition>) => void;
  onMove: (offset: -1 | 1) => void;
  onRemove: () => void;
}

export function StageEditor({ stage, index, stages, roles, ownerOf, onChange, onMove, onRemove }: StageEditorProps) {
  return (
    <article className="card stack">
      <div className="spread">
        <div className="row">
          <span className="strong">{stage.number} ·</span>
          <input className="input" aria-label={`Name of stage ${String(stage.number)}`} value={stage.name} onChange={(event) => { onChange({ name: event.target.value }); }} />
          <input className="input" aria-label={`Key of stage ${String(stage.number)}`} value={stage.key} onChange={(event) => { onChange({ key: event.target.value }); }} />
        </div>
        <div className="row">
          <Button variant="ghost" onClick={() => { onMove(-1); }} disabled={index === 0} aria-label="Move up">
            ↑
          </Button>
          <Button variant="ghost" onClick={() => { onMove(1); }} disabled={index === stages.length - 1} aria-label="Move down">
            ↓
          </Button>
          <Button variant="danger" onClick={onRemove}>
            Remove
          </Button>
        </div>
      </div>
      <div className="row">
        <label className="field">
          Owner
          <OwnerField stage={stage} roles={roles} ownerOf={ownerOf} onChange={onChange} />
        </label>
        <label className="field">
          Output
          <select value={stage.outputKind} onChange={(event) => { onChange({ outputKind: event.target.value }); }}>
            {outputKinds.map((kind) => (
              <option key={kind}>{kind}</option>
            ))}
          </select>
        </label>
        <label className="field">
          Require approval after this stage
          <input className="input" placeholder="none" value={stage.gateAfter ?? ""} onChange={(event) => { onChange({ gateAfter: event.target.value.trim() || null }); }} />
        </label>
        <label className="row small">
          <input type="checkbox" checked={stage.needsWorkspace} onChange={(event) => { onChange({ needsWorkspace: event.target.checked }); }} />
          Uses the working copy
        </label>
      </div>
      {index > 0 && <ReworkTargets stage={stage} earlier={stages.slice(0, index)} onChange={onChange} />}
      <Details summary="Goal, purpose, and expected output">
        <div className="stack">
          {textFields.map((field) => (
            <label className="field" key={field}>
              {humanize(field)}
              <textarea rows={2} value={stage[field]} onChange={(event) => { onChange({ [field]: event.target.value }); }} />
            </label>
          ))}
        </div>
      </Details>
    </article>
  );
}

function OwnerField({ stage, roles, ownerOf, onChange }: Pick<StageEditorProps, "stage" | "roles" | "ownerOf" | "onChange">) {
  const assignments = Object.entries(stage.assignments);
  if (assignments.length > 0) {
    return <span className="muted small">{assignments.map(([area, role]) => `${area}: ${ownerOf(role)}`).join(", ")}</span>;
  }
  return (
    <select value={stage.ownerRole ?? ""} onChange={(event) => { onChange({ ownerRole: event.target.value || null }); }}>
      <option value="">No owner</option>
      {roles.map((role) => (
        <option key={role} value={role}>
          {ownerOf(role)}
        </option>
      ))}
    </select>
  );
}

function ReworkTargets({ stage, earlier, onChange }: { stage: StageDefinition; earlier: StageDefinition[]; onChange: StageEditorProps["onChange"] }) {
  const toggle = (key: string, checked: boolean) => {
    onChange({ reworkTargets: checked ? [...stage.reworkTargets, key] : stage.reworkTargets.filter((target) => target !== key) });
  };
  return (
    <div className="row small">
      <span className="muted">May send work back to:</span>
      {earlier.map((candidate) => (
        <label key={candidate.key} className="row">
          <input type="checkbox" checked={stage.reworkTargets.includes(candidate.key)} onChange={(event) => { toggle(candidate.key, event.target.checked); }} />
          {candidate.name}
        </label>
      ))}
    </div>
  );
}
