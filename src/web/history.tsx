import { useState } from "react";
import { loadHistory } from "./api";
import type { HistoryRun } from "./api";
import { useResource } from "./resource";

export function HistoryPage({ initialId = "" }: { initialId?: string }) {
  const { state, refresh } = useResource(loadHistory);
  if (state.kind === "loading") return <p role="status">Loading run history…</p>;
  if (state.kind === "disabled") return <p role="status">Run history is turned off.</p>;
  if (state.kind === "error") {
    return <section className="panel"><p role="status">Couldn’t load run history.</p>
      <button className="outline" onClick={refresh} type="button">Try again</button></section>;
  }
  return <HistoryList runs={state.value} refresh={refresh} initialId={initialId} />;
}

function HistoryList({ runs, refresh, initialId }: {
  runs: HistoryRun[]; refresh: () => void; initialId: string;
}) {
  const [selected, select] = useState(initialId);
  const run = runs.find((item) => item.id === selected) ?? runs[0];
  return (
    <section aria-labelledby="history-title">
      <div className="page-heading">
        <h1 id="history-title">Run history</h1>
        <button className="outline" type="button" onClick={refresh}>Refresh history</button>
      </div>
      {run ? (
        <div className="two-panel">
          <section className="panel sample-list" aria-label="Recorded runs">
            {runs.map((item) => (
              <button className="sample" key={item.id} type="button" aria-pressed={item.id === run.id}
                onClick={() => { select(item.id); }}>
                <strong>{item.title}</strong><small>{workflowState[item.report.state]}</small>
              </button>
            ))}
          </section>
          <section className="panel" aria-label="Recorded timeline">
            <h2>{run.title}</h2>
            <ol className="checks">
              {run.timeline.map((event) => (
                <li key={event.sequence}>
                  <strong>{event.label}</strong>
                  <span>{event.detail}</span>
                  {event.attemptId && <small>Attempt {event.attemptId}</small>}
                </li>
              ))}
            </ol>
          </section>
        </div>
      ) : <p>Start a workflow to record its history.</p>}
    </section>
  );
}

export const workflowState = {
  awaitingApproval: "Waiting for plan approval",
  passed: "Workflow complete",
  stopped: "Workflow stopped",
  rejected: "Plan rejected",
};
