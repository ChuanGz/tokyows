import { engine } from "../../../engine-client/client";
import { runStateLabel, runStateTone } from "../../../engine-client/labels";
import { usePolling } from "../../../engine-client/usePolling";
import { Empty, Notice, Section, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";
import { StartRunForm } from "../components/StartRunForm";

export function RunListPage() {
  const runs = usePolling(engine.runs, "", 5000);

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Runs</h1>
          <p>Each run takes one work item through the flow. You approve, decide, and confirm completion.</p>
        </div>
      </header>

      <Section title="Start a run">
        <StartRunForm onStarted={(runId) => (window.location.hash = `#/runs/${runId}`)} />
      </Section>

      <Section title="All runs">
        {runs.error && <Notice tone="critical">{runs.error}</Notice>}
        {runs.data?.length === 0 && <Empty>No runs yet.</Empty>}
        {runs.data && runs.data.length > 0 && (
          <table className="table card" style={{ padding: 0 }}>
            <thead>
              <tr>
                <th>Work item</th>
                <th>Status</th>
                <th>Stage</th>
                <th>Started</th>
                <th>Updated</th>
              </tr>
            </thead>
            <tbody>
              {runs.data.map((run) => (
                <tr key={run.id}>
                  <td>
                    <a href={`#/runs/${run.id}`}>{run.workLabel}</a>
                  </td>
                  <td>
                    <Tag tone={runStateTone[run.state]}>{runStateLabel[run.state]}</Tag>
                  </td>
                  <td>{run.stageNumber ? `${String(run.stageNumber)} · ${String(run.stageKey)}` : "—"}</td>
                  <td className="small">
                    {run.startedBy}
                    <br />
                    <span className="muted">{timeAgo(run.createdAt)}</span>
                  </td>
                  <td className="muted small">{timeAgo(run.updatedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Section>
    </>
  );
}
