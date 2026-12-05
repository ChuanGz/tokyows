import type { HandoffRecord, QuestionRecord } from "../../../engine-client/types";
import { Empty, Section, Tag } from "../../../ui/controls";
import { humanize, timeAgo } from "../../../ui/format";

export function ExchangeList({ handoffs, questions }: { handoffs: HandoffRecord[]; questions: QuestionRecord[] }) {
  return (
    <>
      <Section title="Handoffs">
        {handoffs.length === 0 && <Empty>No handoffs yet.</Empty>}
        <div className="stack">
          {[...handoffs].reverse().map((handoff) => (
            <article key={handoff.id} className="card">
              <div className="spread">
                <span>
                  <span className="strong">{handoff.senderLabel}</span> → <span className="strong">{handoff.recipientLabel}</span>
                </span>
                <span className="muted small">
                  {humanize(handoff.fromStage)} → {humanize(handoff.toStage)} · {timeAgo(handoff.createdAt)}
                </span>
              </div>
              <dl className="facts" style={{ marginTop: "0.5rem" }}>
                <dt>Goal</dt>
                <dd>{handoff.goal}</dd>
                <dt>Context</dt>
                <dd style={{ whiteSpace: "pre-wrap" }}>{handoff.context}</dd>
                <dt>Expected</dt>
                <dd>{handoff.expectedOutput}</dd>
                {handoff.openQuestions.length > 0 && (
                  <>
                    <dt>Open questions</dt>
                    <dd>{handoff.openQuestions.join(" · ")}</dd>
                  </>
                )}
              </dl>
            </article>
          ))}
        </div>
      </Section>

      <Section title="Questions between Agents">
        {questions.length === 0 && <Empty>No Agent has asked a teammate anything.</Empty>}
        <div className="stack">
          {questions.map((question) => (
            <article key={question.id} className="card">
              <div className="spread">
                <span>
                  <span className="strong">{question.fromLabel}</span> asked {question.toLabel ?? humanize(question.toRole)}
                </span>
                <Tag tone={question.status === "Answered" ? "good" : question.status === "Unresolved" ? "serious" : "neutral"}>{question.status}</Tag>
              </div>
              <p>{question.question}</p>
              {question.answer && <p className="small">Answer: {question.answer}</p>}
              {question.blocker && <p className="small">Why it stays open: {question.blocker}</p>}
            </article>
          ))}
        </div>
      </Section>
    </>
  );
}
