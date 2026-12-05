import type { LessonKind, LessonRecord } from "../engine-client/types";
import { Tag } from "./controls";
import type { Tone } from "./controls";
import { timeAgo } from "./format";

const kindLabels: Record<LessonKind, string> = {
  decision: "Operator decision",
  correction: "Team Lead corrected",
  "confirmed-advice": "Advice confirmed",
  "change-request": "Changes requested",
};

const kindTones: Record<LessonKind, Tone> = {
  decision: "info",
  correction: "warning",
  "confirmed-advice": "good",
  "change-request": "warning",
};

export function LessonList({ lessons, showRun = true }: { lessons: LessonRecord[]; showRun?: boolean }) {
  return (
    <div className="stack">
      {lessons.map((lesson) => (
        <article className="card" key={lesson.id}>
          <div className="spread">
            <span>
              <Tag tone={kindTones[lesson.kind]}>{kindLabels[lesson.kind]}</Tag> <span className="strong">{lesson.lesson}</span>
            </span>
            <span className="muted small">
              {showRun && (
                <>
                  <a href={`#/runs/${encodeURIComponent(lesson.runId)}`}>{lesson.workLabel}</a> ·{" "}
                </>
              )}
              {lesson.stageKey} · {lesson.recordedBy} · {timeAgo(lesson.createdAt)}
            </span>
          </div>
          <p className="small">Situation: {lesson.situation}</p>
          <p className="small muted">Why: {lesson.reason}</p>
        </article>
      ))}
    </div>
  );
}
