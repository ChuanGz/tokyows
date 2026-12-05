import { useState } from "react";
import type { GuidanceRecord, GuidanceReply } from "../../../engine-client/types";
import { Button, Details, Empty, Notice, Tag } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";
import { useRunControl } from "../state/useRunControl";

export function GuidanceList({ guidance, runId, revision, onChanged }: { guidance: GuidanceRecord[]; runId: string; revision: number; onChanged: () => void }) {
  const control = useRunControl(runId, revision, onChanged);

  if (guidance.length === 0) {
    return <Empty>No Agent has asked the Team Lead for help in this run.</Empty>;
  }

  return (
    <div className="stack">
      {control.result && <Notice tone={control.result.succeeded ? "good" : "warning"}>{control.result.message}</Notice>}
      {[...guidance].reverse().map((request) => (
        <GuidanceCard key={request.id} request={request} send={control.send} busy={control.busy} />
      ))}
    </div>
  );
}

type Send = ReturnType<typeof useRunControl>["send"];

const statusTone = { Answered: "good", Pending: "neutral", Unavailable: "critical" } as const;
const verdictTone = { Approve: "good", Revise: "warning", Reject: "critical" } as const;

function GuidanceCard({ request, send, busy }: { request: GuidanceRecord; send: Send; busy: boolean }) {
  return (
    <article className="card attempt">
      <div className="spread">
        <span>
          <span className="strong">{request.requesterLabel}</span>
          <span className="muted small">
            {" "}
            · {request.stageNumber} · {request.stageName} · {request.trigger === "no-diagnosis" ? "could not diagnose" : "failed repeatedly"}
          </span>
        </span>
        <div className="row">
          <Tag tone="info">{request.requestType === "Ideas" ? "Asks for ideas" : "Asks for a decision on a proposal"}</Tag>
          <Tag tone={statusTone[request.status]}>{request.status}</Tag>
        </div>
      </div>

      <RequestFacts request={request} />

      <Details summary={`Progress trace (${String(request.trace.length)} steps)`}>
        <ol className="trace">
          {request.trace.map((step, index) => (
            <li key={index}>
              <span className="strong">{step.step}</span> using {step.approach}
              {step.blocker && <> — blocked by {step.blocker}</>}
              {step.diagnosis && <span className="muted"> (why: {step.diagnosis})</span>}
            </li>
          ))}
        </ol>
      </Details>

      {request.reply && <Reply request={request} reply={request.reply} />}

      {request.status !== "Pending" && <Feedback request={request} send={send} busy={busy} />}
    </article>
  );
}

function RequestFacts({ request }: { request: GuidanceRecord }) {
  return (
    <dl className="facts">
      <dt>Goal</dt>
      <dd>{request.goal}</dd>
      <dt>Big picture</dt>
      <dd>{request.purpose}</dd>
      <dt>Question</dt>
      <dd className="strong">{request.question}</dd>
      {request.proposal && (
        <>
          <dt>Proposal</dt>
          <dd>{request.proposal}</dd>
        </>
      )}
      {request.diagnosis && (
        <>
          <dt>Diagnosis</dt>
          <dd>
            {request.diagnosis.known ? request.diagnosis.cause : "Unknown"}
            {request.diagnosis.confident && <span className="muted"> · sure about: {request.diagnosis.confident}</span>}
            {request.diagnosis.unsure && <span className="muted"> · unsure: {request.diagnosis.unsure}</span>}
          </dd>
        </>
      )}
    </dl>
  );
}

function Reply({ request, reply }: { request: GuidanceRecord; reply: GuidanceReply }) {
  return (
    <div className="card" style={{ background: "var(--surface-2)" }}>
      <div className="spread">
        <span className="strong">{request.advisorLabel}</span>
        {request.answeredAt && <span className="muted small">{timeAgo(request.answeredAt)}</span>}
      </div>
      {reply.understandingCheck && <p className="small">On the diagnosis: {reply.understandingCheck}</p>}
      {reply.verdict && (
        <p>
          Verdict: <Tag tone={verdictTone[reply.verdict]}>{reply.verdict}</Tag>
        </p>
      )}
      {reply.options.length > 0 && (
        <ol className="small">
          {reply.options.map((option) => (
            <li key={option.rank}>
              <span className="strong">{option.option}</span> — {option.rationale}
            </li>
          ))}
        </ol>
      )}
      <p>
        <span className="strong">Next step:</span> {reply.recommendedNextStep}
      </p>
      <p className="small muted">{reply.rationale}</p>
    </div>
  );
}

function Feedback({ request, send, busy }: { request: GuidanceRecord; send: Send; busy: boolean }) {
  const [note, setNote] = useState("");

  if (request.feedbackVerdict) {
    return (
      <p className="small">
        <Tag tone={request.feedbackVerdict === "confirmed" ? "good" : "warning"}>{humanize(request.feedbackVerdict)}</Tag> by {request.feedbackBy}
        {request.feedbackNote && <> — {request.feedbackNote}</>}
      </p>
    );
  }

  return (
    <div className="row">
      <span className="small strong">Was the advice right?</span>
      <Button disabled={busy} onClick={() => { void send({ action: "advice-feedback", targetId: request.id, choice: "confirmed", note: note || undefined }); }}>
        Confirm
      </Button>
      <input className="input" style={{ flex: 1, minWidth: "12rem" }} placeholder="The right advice (required to correct)" value={note} onChange={(event) => { setNote(event.target.value); }} />
      <Button disabled={busy || note.trim().length === 0} onClick={() => { void send({ action: "advice-feedback", targetId: request.id, choice: "corrected", note }); }}>
        Correct
      </Button>
    </div>
  );
}
