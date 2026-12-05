import { FeaturePage } from "./FeaturePage";
import { workflowState } from "./history";
import { loadHome } from "./workbench-api";

export function HomePage({ onOpenHistory }: { onOpenHistory: ((id: string) => void) | undefined }) {
  return (
    <FeaturePage title="Home" load={loadHome}>
      {(home) => (
        <>
          <dl className="metric-grid">
            <div className="panel"><dt>Recent runs</dt><dd>{home.total}</dd></div>
            <div className="panel"><dt>Waiting for approval</dt><dd>{home.waiting}</dd></div>
            <div className="panel"><dt>Completed</dt><dd>{home.completed}</dd></div>
            <div className="panel"><dt>Need attention</dt><dd>{home.needsAttention}</dd></div>
          </dl>
          <section className="panel" aria-labelledby="recent-runs">
            <h2 id="recent-runs">Recent workflow runs</h2>
            {home.recent.length === 0 ? <p>Start a workflow to see activity here.</p> : (
              <ol className="checks">
                {home.recent.map((run) => (
                  <li key={run.id}>
                    <strong>{run.title}</strong>
                    <span>{run.project} · {workflowState[run.state]}</span>
                    {onOpenHistory && (
                      <button className="text-button" type="button" onClick={() => { onOpenHistory(run.id); }}>View run</button>
                    )}
                  </li>
                ))}
              </ol>
            )}
          </section>
        </>
      )}
    </FeaturePage>
  );
}
