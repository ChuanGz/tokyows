import { useState } from "react";
import { alertKindLabel } from "../../../engine-client/labels";
import type { RunDetail, StageDefinition } from "../../../engine-client/types";
import { Button, Notice, Tag } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";
import { canCancel, pendingActions, type PendingAction } from "../state/pendingActions";
import { useRunControl } from "../state/useRunControl";

export function ActionPanel({ detail, stages, onChanged }: { detail: RunDetail; stages: StageDefinition[]; onChanged: () => void }) {
  const control = useRunControl(detail.run.id, detail.run.revision, onChanged);
  const actions = pendingActions(detail);

  return (
    <div className="stack" style={{ marginTop: "1rem" }}>
      {control.result && (
        <Notice tone={control.result.succeeded ? "good" : control.result.error === "Conflict" ? "warning" : "critical"}>{control.result.message}</Notice>
      )}
      {actions.map((action) => (
        <ActionCard key={keyOf(action)} action={action} stages={stages} send={control.send} busy={control.busy} />
      ))}
      {canCancel(detail) && (
        <div className="row" style={{ justifyContent: "flex-end" }}>
          <CancelButton send={control.send} busy={control.busy} />
        </div>
      )}
    </div>
  );
}

type Send = ReturnType<typeof useRunControl>["send"];

function ActionCard({ action, stages, send, busy }: { action: PendingAction; stages: StageDefinition[]; send: Send; busy: boolean }) {
  switch (action.kind) {
    case "decision":
      return <DecisionCard action={action} send={send} busy={busy} />;
    case "gate":
      return <GateCard action={action} stages={stages} send={send} busy={busy} />;
    case "resume":
      return <ResumeCard send={send} busy={busy} />;
    case "alert":
      return <AlertCard action={action} send={send} busy={busy} />;
  }
}

function DecisionCard({ action, send, busy }: { action: Extract<PendingAction, { kind: "decision" }>; send: Send; busy: boolean }) {
  const { decision } = action;
  const [choice, setChoice] = useState(decision.recommendation);
  const [note, setNote] = useState("");
  const options = Array.from(new Set([decision.recommendation, ...decision.options]));

  return (
    <div className="card action action-warning">
      <div className="spread">
        <Tag tone="warning">{decision.kind === "Business" ? "Business decision" : "Lasting-impact decision"}</Tag>
        <span className="muted small">
          Asked by {decision.requestedBy} · {timeAgo(decision.createdAt)}
        </span>
      </div>
      <h3 style={{ marginTop: "0.5rem" }}>{decision.question}</h3>
      <dl className="facts">
        <dt>Recommended</dt>
        <dd>
          {decision.recommendation} — {decision.reason}
        </dd>
        <dt>If not decided</dt>
        <dd>{decision.consequence}</dd>
        <dt>Waiting</dt>
        <dd>{decision.waitingWork}</dd>
      </dl>
      <fieldset className="choices">
        <legend className="small strong">Your decision</legend>
        {options.map((option) => (
          <label key={option} className="row small">
            <input type="radio" name={decision.id} checked={choice === option} onChange={() => { setChoice(option); }} />
            {option}
            {option === decision.recommendation && <span className="muted">(recommended)</span>}
          </label>
        ))}
        <label className="row small">
          <input type="radio" name={decision.id} checked={!options.includes(choice)} onChange={() => { setChoice(""); }} />
          Other:
          <input className="input" value={options.includes(choice) ? "" : choice} onChange={(event) => { setChoice(event.target.value); }} placeholder="Your own choice" />
        </label>
      </fieldset>
      <textarea className="input" placeholder="Note for the Agent (optional)" value={note} onChange={(event) => { setNote(event.target.value); }} />
      <div className="row">
        <Button variant="primary" disabled={busy || choice.trim().length === 0} onClick={() => { void send({ action: "decide", targetId: decision.id, choice: choice.trim(), note: note || undefined }); }}>
          Decide
        </Button>
      </div>
    </div>
  );
}

function gateText(completion: boolean, stage: StageDefinition | undefined, stageKey: string) {
  if (completion) {
    return {
      tag: "Confirm completion",
      explanation: "Feedback recommends completion. Only your confirmation records Done. Check the evidence and usage tabs first.",
      approve: "Confirm Done",
      sendBack: "Send back to Implement",
    };
  }
  return {
    tag: `Approve ${stage?.name ?? stageKey}`,
    explanation: `Approving hands ${stage?.name ?? "this stage"}'s output to the next stage. Rejecting sends it back with your reason.`,
    approve: "Approve",
    sendBack: `Send back to ${stage?.name ?? "this stage"}`,
  };
}

function GateCard({ action, stages, send, busy }: { action: Extract<PendingAction, { kind: "gate" }>; stages: StageDefinition[]; send: Send; busy: boolean }) {
  const { gate } = action;
  const completion = gate.gateKey === "completion-confirmation";
  const [note, setNote] = useState("");
  const [target, setTarget] = useState("");
  const stage = stages.find((candidate) => candidate.key === gate.stageKey);
  const text = gateText(completion, stage, gate.stageKey);
  const lastStage = stage?.number ?? 99;

  return (
    <div className={`card action ${completion ? "action-good" : "action-warning"}`}>
      <div className="spread">
        <Tag tone={completion ? "good" : "warning"}>{text.tag}</Tag>
        <span className="muted small">Waiting {timeAgo(gate.openedAt)}</span>
      </div>
      <p>{gate.summary}</p>
      <p className="small muted">{text.explanation}</p>
      <textarea className="input" placeholder="Reason (required to reject)" value={note} onChange={(event) => { setNote(event.target.value); }} />
      <div className="row">
        <Button variant="primary" disabled={busy} onClick={() => { void send({ action: "approve", targetId: gate.id, note: note || undefined }); }}>
          {text.approve}
        </Button>
        <select className="input" value={target} onChange={(event) => { setTarget(event.target.value); }} aria-label="Send back to">
          <option value="">{text.sendBack}</option>
          {stages
            .filter((candidate) => candidate.number <= lastStage)
            .map((candidate) => (
              <option key={candidate.key} value={candidate.key}>
                Send back to {candidate.label}
              </option>
            ))}
        </select>
        <Button disabled={busy || note.trim().length === 0} onClick={() => { void send({ action: "reject", targetId: gate.id, note, reworkTarget: target || undefined }); }}>
          Reject
        </Button>
      </div>
    </div>
  );
}

function ResumeCard({ send, busy }: { send: Send; busy: boolean }) {
  const [note, setNote] = useState("");
  return (
    <div className="card action action-critical">
      <Tag tone="critical">Blocked</Tag>
      <p>The run stopped. Read the alert below, fix the cause or give direction, then resume. Your note goes to the Agent.</p>
      <textarea className="input" placeholder="Direction for the Agent" value={note} onChange={(event) => { setNote(event.target.value); }} />
      <div className="row">
        <Button variant="primary" disabled={busy} onClick={() => { void send({ action: "resume", note: note || undefined }); }}>
          Resume run
        </Button>
      </div>
    </div>
  );
}

function AlertCard({ action, send, busy }: { action: Extract<PendingAction, { kind: "alert" }>; send: Send; busy: boolean }) {
  const { alert } = action;
  const [note, setNote] = useState("");
  return (
    <div className="card action action-serious">
      <div className="spread">
        <Tag tone="serious">{alertKindLabel[alert.kind]}</Tag>
        <span className="muted small">
          {alert.occurrences > 1 ? `${String(alert.occurrences)} times · ` : ""}
          {timeAgo(alert.updatedAt)}
        </span>
      </div>
      <h3 style={{ marginTop: "0.5rem" }}>{alert.title}</h3>
      <dl className="facts">
        <dt>Who</dt>
        <dd>{alert.parties}</dd>
        {alert.rootStage && (
          <>
            <dt>Root stage</dt>
            <dd>{humanize(alert.rootStage)}</dd>
          </>
        )}
        <dt>Evidence</dt>
        <dd style={{ whiteSpace: "pre-wrap" }}>{alert.evidence}</dd>
        <dt>Impact</dt>
        <dd>{alert.impact}</dd>
        <dt>Action</dt>
        <dd>{alert.actionNeeded}</dd>
      </dl>
      <div className="row">
        <input className="input" placeholder="Note (optional)" value={note} onChange={(event) => { setNote(event.target.value); }} />
        <Button disabled={busy} onClick={() => { void send({ action: "resolve-alert", targetId: alert.id, note: note || undefined }); }}>
          Mark resolved
        </Button>
      </div>
    </div>
  );
}

function CancelButton({ send, busy }: { send: Send; busy: boolean }) {
  return (
    <Button
      variant="danger"
      disabled={busy}
      onClick={() => {
        const reason = window.prompt("Cancel this run? Give a reason:");
        if (reason !== null) {
          void send({ action: "cancel", note: reason || undefined });
        }
      }}
    >
      Cancel run
    </Button>
  );
}

function keyOf(action: PendingAction): string {
  switch (action.kind) {
    case "decision":
      return action.decision.id;
    case "gate":
      return action.gate.id;
    case "alert":
      return action.alert.id;
    case "resume":
      return "resume";
  }
}
