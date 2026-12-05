import { useEffect, useState } from "react";
import { engine } from "../../../engine-client/client";
import type { FlowDefinition, FlowView, Problem, StageDefinition, TeamResponse, VersionResult } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Notice, Section, Tag } from "../../../ui/controls";
import type { Tone } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";
import { FlowDiagram } from "../components/FlowDiagram";
import { StageCard } from "../components/StageCard";
import { StageEditor } from "../components/StageEditor";
import { addStage, moveStage, removeStage, renumber, sameFlow } from "../state/flowDraft";

const limitFields = [
  ["failuresBeforeGuidance", "Goal failures before the Agent asks the Team Lead"],
  ["attemptsAfterGuidance", "Attempts after guidance before the run blocks and the operator is alerted"],
  ["maxReworksPerRun", "Upstream reworks per run before the run blocks"],
  ["upstreamAlertThreshold", "Reworks caused by the same stage before the operator gets an early alert"],
] as const;

function resultTone(result: VersionResult<FlowView>): Tone {
  if (result.succeeded) return "good";
  return result.error === "Conflict" ? "warning" : "critical";
}

function teamLookup(team: TeamResponse | undefined) {
  const roles = team?.current.agents.map((agent) => agent.roleKey) ?? [];
  const ownerOf = (role: string) => team?.agents.find((agent) => agent.roleKey === role)?.label ?? humanize(role);
  return { roles, ownerOf };
}

export function FlowPage() {
  const flow = usePolling(engine.flow, "", 60000);
  const team = usePolling(engine.team, "", 60000);
  const active = flow.data?.active;
  if (flow.error) return <Notice tone="critical">{flow.error}</Notice>;
  if (!flow.data || !active) return <p className="muted">Loading…</p>;
  return <FlowEditor view={flow.data} active={active} team={team.data} onSaved={flow.refresh} />;
}

function FlowEditor({ view, active, team, onSaved }: { view: FlowView; active: FlowDefinition; team: TeamResponse | undefined; onSaved: () => void }) {
  const [draft, setDraft] = useState<FlowDefinition>();
  const [preview, setPreview] = useState<Problem[]>([]);
  const [notes, setNotes] = useState("");
  const [result, setResult] = useState<VersionResult<FlowView>>();
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!draft) return;
    const timer = window.setTimeout(() => {
      engine.validateFlow(draft).then(setPreview).catch(() => { setPreview([]); });
    }, 400);
    return () => { window.clearTimeout(timer); };
  }, [draft]);

  const { roles, ownerOf } = teamLookup(team);
  const dirty = draft !== undefined && !sameFlow(draft, active);

  const onActivate = async () => {
    if (!draft) return;
    setBusy(true);
    const outcome = await engine.activateFlow(view.revision, draft, notes);
    setResult(outcome);
    setBusy(false);
    if (outcome.succeeded) {
      setDraft(undefined);
      setNotes("");
      onSaved();
    }
  };

  const onRollback = async (toRevision: number) => {
    setBusy(true);
    const outcome = await engine.rollbackFlow(view.revision, toRevision);
    setResult(outcome);
    setBusy(false);
    if (outcome.succeeded) onSaved();
  };

  return (
    <>
      <FlowHeader
        view={view}
        active={active}
        draft={draft}
        notes={notes}
        canActivate={dirty && preview.length === 0 && !busy}
        busy={busy}
        onNotes={setNotes}
        onEdit={() => { setDraft(active); }}
        onDiscard={() => { setDraft(undefined); }}
        onActivate={() => { void onActivate(); }}
      />
      {result && <ResultNotice result={result} />}
      <ProblemList problems={draft ? preview : view.problems} editing={draft !== undefined} />
      <DraftValid show={dirty && preview.length === 0} />
      <FlowDiagram stages={(draft ?? active).stages} ownerOf={ownerOf} />
      {draft ? <DraftStages draft={draft} roles={roles} ownerOf={ownerOf} onDraft={setDraft} /> : <ActiveStages active={active} ownerOf={ownerOf} />}
      <LimitsSection active={active} draft={draft} onDraft={setDraft} />
      <RevisionsSection view={view} active={active} busy={busy} onRollback={(revision) => { void onRollback(revision); }} />
    </>
  );
}

interface FlowHeaderProps {
  view: FlowView;
  active: FlowDefinition;
  draft: FlowDefinition | undefined;
  notes: string;
  canActivate: boolean;
  busy: boolean;
  onNotes: (notes: string) => void;
  onEdit: () => void;
  onDiscard: () => void;
  onActivate: () => void;
}

function FlowHeader({ view, active, draft, notes, canActivate, busy, onNotes, onEdit, onDiscard, onActivate }: FlowHeaderProps) {
  const valid = view.problems.length === 0;
  return (
    <header className="page-header">
      <div>
        <h1>{active.name} flow</h1>
        <p>
          {active.description} Revision {view.revision}, version {active.version}. Active runs keep the flow they started on.
        </p>
      </div>
      <div className="row">
        <Tag tone={valid ? "good" : "critical"}>{valid ? "Valid" : `${String(view.problems.length)} problems`}</Tag>
        {!draft && (
          <Button variant="primary" onClick={onEdit}>
            Edit as new version
          </Button>
        )}
        {draft && (
          <>
            <input className="input" placeholder="What changed and why" aria-label="Version notes" value={notes} onChange={(event) => { onNotes(event.target.value); }} />
            <Button onClick={onDiscard}>Discard</Button>
            <Button variant="primary" onClick={onActivate} disabled={!canActivate}>
              {busy ? "Activating…" : "Activate"}
            </Button>
          </>
        )}
      </div>
    </header>
  );
}

function ResultNotice({ result }: { result: VersionResult<FlowView> }) {
  return (
    <Notice tone={resultTone(result)}>
      {result.message}
      {result.problems.length > 0 && (
        <ul>
          {result.problems.map((problem) => (
            <li key={problem}>{problem}</li>
          ))}
        </ul>
      )}
    </Notice>
  );
}

function ProblemList({ problems, editing }: { problems: Problem[]; editing: boolean }) {
  return (
    <>
      {problems.map((problem) => (
        <Notice key={`${problem.subject}-${problem.message}`} tone={editing ? "warning" : "critical"}>
          {problem.subject}: {problem.message}
        </Notice>
      ))}
    </>
  );
}

function DraftValid({ show }: { show: boolean }) {
  return show ? <Notice tone="good">The draft is valid and can be activated.</Notice> : null;
}

function DoneCard() {
  return (
    <div className="card">
      <span className="strong">Done</span>
      <span className="muted"> — only after the operator confirms completion.</span>
    </div>
  );
}

function ActiveStages({ active, ownerOf }: { active: FlowDefinition; ownerOf: (role: string) => string }) {
  return (
    <Section title="Stages">
      <div className="stack">
        {active.stages.map((stage) => <StageCard key={stage.key} stage={stage} ownerOf={ownerOf} />)}
        <DoneCard />
      </div>
    </Section>
  );
}

function DraftStages({ draft, roles, ownerOf, onDraft }: { draft: FlowDefinition; roles: string[]; ownerOf: (role: string) => string; onDraft: (draft: FlowDefinition) => void }) {
  const setStages = (stages: StageDefinition[]) => { onDraft({ ...draft, stages }); };
  const setStage = (index: number, change: Partial<StageDefinition>) => {
    setStages(renumber(draft.stages.map((stage, at) => (at === index ? { ...stage, ...change } : stage))));
  };
  return (
    <Section title="Stages" aside={<Button onClick={() => { setStages(addStage(draft.stages, roles[0] ?? "")); }}>Add stage</Button>}>
      <div className="stack">
        {draft.stages.map((stage, index) => (
          <StageEditor
            key={`${String(index)}-${stage.key}`}
            stage={stage}
            index={index}
            stages={draft.stages}
            roles={roles}
            ownerOf={ownerOf}
            onChange={(change) => { setStage(index, change); }}
            onMove={(offset) => { setStages(moveStage(draft.stages, index, offset)); }}
            onRemove={() => { setStages(removeStage(draft.stages, stage.key)); }}
          />
        ))}
        <DoneCard />
      </div>
    </Section>
  );
}

function LimitsSection({ active, draft, onDraft }: { active: FlowDefinition; draft: FlowDefinition | undefined; onDraft: (draft: FlowDefinition) => void }) {
  return (
    <Section title="Limits">
      <table className="table card" style={{ padding: 0 }}>
        <tbody>
          {limitFields.map(([field, label]) => (
            <tr key={field}>
              <td>{label}</td>
              <td className="num">
                {draft ? (
                  <input
                    className="input"
                    type="number"
                    min={0}
                    aria-label={label}
                    value={draft.limits[field]}
                    onChange={(event) => { onDraft({ ...draft, limits: { ...draft.limits, [field]: Number(event.target.value) } }); }}
                  />
                ) : (
                  active.limits[field]
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}

function RevisionsSection({ view, active, busy, onRollback }: { view: FlowView; active: FlowDefinition; busy: boolean; onRollback: (revision: number) => void }) {
  return (
    <Section title="Revisions">
      <table className="table card" style={{ padding: 0 }}>
        <thead>
          <tr>
            <th>Revision</th>
            <th>Version</th>
            <th>Activated</th>
            <th>By</th>
            <th>Notes</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {view.history.map((entry) => (
            <tr key={entry.revision}>
              <td className="strong">{entry.revision}</td>
              <td className="muted small">{entry.version}</td>
              <td>{timeAgo(entry.createdAt)}</td>
              <td>{entry.actor}</td>
              <td className="muted">{entry.notes ?? "—"}</td>
              <td>
                {entry.revision !== view.revision && entry.version !== active.version && (
                  <Button variant="ghost" onClick={() => { onRollback(entry.revision); }} disabled={busy}>
                    Roll back to this
                  </Button>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Section>
  );
}
