import { engine } from "../../../engine-client/client";
import type { StandInRecord } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Empty, Notice, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

const tone = { Applied: "good", Advice: "warning", Pending: "neutral", Failed: "critical" } as const;

export function StandInList({ runId }: { runId: string }) {
  const view = usePolling(() => engine.standIn(runId), runId, 10000);

  const data = view.data;
  if (view.error) return <Notice tone="critical">{view.error}</Notice>;
  if (!data) return <p className="muted">Loading…</p>;
  if (!data.enabled && data.answers.length === 0) return <Empty>The operator stand-in is off.</Empty>;
  if (data.answers.length === 0) return <Empty>{data.label} has not answered anything in this run.</Empty>;

  return (
    <div className="stack">
      {[...data.answers].reverse().map((answer) => (
        <Answer key={answer.id} answer={answer} label={data.label} />
      ))}
    </div>
  );
}

function Answer({ answer, label }: { answer: StandInRecord; label: string }) {
  return (
    <article className="card attempt">
      <div className="spread">
        <span>
          <span className="strong">{label}</span>
          <span className="muted small">
            {" "}
            · answered a {answer.subjectKind} {timeAgo(answer.answeredAt ?? answer.createdAt)}
          </span>
        </span>
        <div className="row">
          {answer.confidence && <Tag tone="info">{answer.confidence} confidence</Tag>}
          {answer.needsOperator && <Tag tone="warning">Needs operator review</Tag>}
          <Tag tone={tone[answer.status]}>{answer.status}</Tag>
        </div>
      </div>
      <dl className="facts">
        <Fact term="Direction" value={answer.direction} className="strong" />
        <Fact term="Choice" value={answer.choice} />
        <Fact term="Why" value={answer.rationale} />
        <Fact term="Sources" value={answer.sources.join(", ")} />
        <Fact term="Operator decision needed" value={answer.operatorQuestion} />
        <Fact term="Outcome" value={answer.outcome || answer.error ? answer.error ?? answer.outcome : null} />
      </dl>
    </article>
  );
}

function Fact({ term, value, className }: { term: string; value: string | null; className?: string }) {
  if (!value) return null;
  return (
    <>
      <dt>{term}</dt>
      <dd className={className}>{value}</dd>
    </>
  );
}
