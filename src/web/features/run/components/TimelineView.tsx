import { useEffect, useRef, useState } from "react";
import { engine } from "../../../engine-client/client";
import type { TimelineCategory, TimelineEntry } from "../../../engine-client/types";
import { Details, Empty, Pre } from "../../../ui/controls";
import { clock } from "../../../ui/format";

const categories: TimelineCategory[] = ["Run", "Stage", "Work", "Handoff", "Human", "Escalation", "Alert"];

export function TimelineView({ runId }: { runId: string }) {
  const [entries, setEntries] = useState<TimelineEntry[]>([]);
  const [hidden, setHidden] = useState<Set<TimelineCategory>>(new Set());
  const [error, setError] = useState<string>();
  const lastSeq = useRef(0);

  useEffect(() => {
    lastSeq.current = 0;
    setEntries([]);
    let stopped = false;

    async function poll() {
      try {
        const fresh = await engine.timeline(runId, lastSeq.current);
        const newest = fresh.at(-1);
        if (!stopped && newest) {
          lastSeq.current = newest.seq;
          setEntries((current) => [...current, ...fresh]);
        }
        setError(undefined);
      } catch (reason) {
        setError(reason instanceof Error ? reason.message : String(reason));
      }
    }

    void poll();
    const timer = window.setInterval(() => void poll(), 2500);
    return () => {
      stopped = true;
      window.clearInterval(timer);
    };
  }, [runId]);

  const visible = entries.filter((entry) => !hidden.has(entry.category)).slice().reverse();

  return (
    <div>
      <div className="timeline-filters" role="group" aria-label="Show entries">
        {categories.map((category) => (
          <label key={category} className="row">
            <input
              type="checkbox"
              checked={!hidden.has(category)}
              onChange={() => { setHidden((current) => {
                  const next = new Set(current);
                  if (next.has(category)) next.delete(category);
                  else next.add(category);
                  return next;
                }); }
              }
            />
            {category}
          </label>
        ))}
      </div>
      {error && <p className="small muted">Timeline refresh failed: {error}</p>}
      {visible.length === 0 && <Empty>No history yet.</Empty>}
      <ol className="timeline">
        {visible.map((entry) => (
          <li key={entry.seq} className={`timeline-entry timeline-cat-${entry.category}`}>
            <time dateTime={entry.at} title={new Date(entry.at).toLocaleString()}>
              {clock(entry.at)}
            </time>
            <span className="timeline-actor">{entry.actor}</span>
            <div>
              {entry.summary}
              <Details summary={<span className="small muted">details</span>}>
                <Pre>{JSON.stringify(entry.details, null, 2)}</Pre>
              </Details>
            </div>
          </li>
        ))}
      </ol>
    </div>
  );
}
