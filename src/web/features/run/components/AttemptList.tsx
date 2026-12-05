import { attemptStateLabel, attemptStateTone } from "../../../engine-client/labels";
import type { AttemptRecord, AttemptResult, FindingRecord } from "../../../engine-client/types";
import { Details, Empty, Pre, Tag } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";

export function AttemptList({ attempts, findings }: { attempts: AttemptRecord[]; findings: FindingRecord[] }) {
  if (attempts.length === 0) {
    return <Empty>No attempts yet.</Empty>;
  }

  return (
    <div className="stack">
      {[...attempts].reverse().map((attempt) => (
        <AttemptCard key={attempt.id} attempt={attempt} findings={findings.filter((finding) => finding.attemptId === attempt.id)} />
      ))}
    </div>
  );
}

function AttemptCard({ attempt, findings }: { attempt: AttemptRecord; findings: FindingRecord[] }) {
  const result = attempt.result;
  return (
    <article className="card attempt">
      <AttemptHeader attempt={attempt} />
      {attempt.note && <p className="small muted" style={{ margin: 0 }}>Why: {attempt.note}</p>}
      {attempt.summary && <p style={{ margin: 0 }}>{attempt.summary}</p>}

      {result && <Criteria result={result} />}
      {result && <CriterionTable result={result} />}
      <Findings findings={findings} />
      {result && <Trace result={result} failed={attempt.state === "Failed"} />}
      {result && <Outputs result={result} />}
    </article>
  );
}

function AttemptHeader({ attempt }: { attempt: AttemptRecord }) {
  return (
    <div className="spread">
      <div className="row">
        <span className="strong">{attempt.agentLabel}</span>
        <span className="muted small">
          {attempt.stageNumber} · {attempt.stageName}
          {attempt.area ? ` (${attempt.area})` : ""}
          {attempt.round > 1 ? ` · round ${String(attempt.round)}` : ""} · {humanize(attempt.trigger)}
        </span>
      </div>
      <div className="row">
        <Tag tone={attemptStateTone[attempt.state]}>{attemptStateLabel[attempt.state]}</Tag>
        <span className="muted small">{timeAgo(attempt.finishedAt ?? attempt.startedAt ?? attempt.createdAt)}</span>
      </div>
    </div>
  );
}

function Criteria({ result }: { result: AttemptResult }) {
  if (result.criteria.length === 0) return null;
  return (
    <Details summary={`Acceptance criteria (${String(result.criteria.length)})`} open>
      <ol className="small">
        {result.criteria.map((criterion) => (
          <li key={criterion}>{criterion}</li>
        ))}
      </ol>
    </Details>
  );
}

function CriterionTable({ result }: { result: AttemptResult }) {
  if (result.criterionResults.length === 0) return null;
  return (
    <table className="table">
      <thead>
        <tr>
          <th>Criterion</th>
          <th>Result</th>
          <th>Evidence</th>
        </tr>
      </thead>
      <tbody>
        {result.criterionResults.map((item) => (
          <tr key={item.criterion}>
            <td>{item.criterion}</td>
            <td>
              <Tag tone={item.passed ? "good" : "critical"}>{item.passed ? "Pass" : "Fail"}</Tag>
            </td>
            <td className="small">{item.evidence}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function Findings({ findings }: { findings: FindingRecord[] }) {
  if (findings.length === 0) return null;
  return (
    <ul className="small">
      {findings.map((finding) => (
        <li key={finding.id}>
          <Tag tone={finding.blocking ? "serious" : "neutral"}>{finding.blocking ? "Blocking" : finding.severity}</Tag> {finding.text}
          {finding.rootStage && <span className="muted"> · caused in {humanize(finding.rootStage)}</span>}
          <span className="muted"> · {humanize(finding.disposition.replace(":", " "))}</span>
        </li>
      ))}
    </ul>
  );
}

function Trace({ result, failed }: { result: AttemptResult; failed: boolean }) {
  if (result.trace.length === 0) return null;
  return (
    <Details summary="What the Agent tried" open={failed}>
      <ol className="trace">
        {result.trace.map((step, index) => (
          <li key={index}>
            <span className="strong">{step.step}</span> using {step.approach}
            {step.blocker && <> — blocked by {step.blocker}</>}
            {step.diagnosis && <span className="muted"> (why: {step.diagnosis})</span>}
          </li>
        ))}
      </ol>
      <DiagnosisLine result={result} />
    </Details>
  );
}

function DiagnosisLine({ result }: { result: AttemptResult }) {
  const diagnosis = result.diagnosis;
  if (!diagnosis) return null;
  return (
    <p className="small">
      <span className="strong">Diagnosis:</span> {diagnosis.known ? diagnosis.cause : "The Agent could not say why."}
      {diagnosis.rootStageKey && <> Root stage: {humanize(diagnosis.rootStageKey)}.</>}
      {diagnosis.unsure && <> Unsure: {diagnosis.unsure}.</>}
    </p>
  );
}

function Outputs({ result }: { result: AttemptResult }) {
  return (
    <>
      {result.interfaceReference && (
        <Details summary="Shared interface reference">
          <Pre>{result.interfaceReference}</Pre>
        </Details>
      )}
      {result.output.trim().length > 0 && (
        <Details summary="Full output">
          <Pre>{result.output}</Pre>
        </Details>
      )}
    </>
  );
}
