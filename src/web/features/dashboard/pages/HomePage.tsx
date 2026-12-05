import { engine } from "../../../engine-client/client";
import { usePolling } from "../../../engine-client/usePolling";
import { Notice, Section } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";
import { AgentActivityList } from "../components/AgentActivityList";
import { StageBoard } from "../components/StageBoard";
import { UrgentList } from "../components/UrgentList";
import { urgentHeadline } from "../state/urgency";

export function HomePage() {
  const overview = usePolling(engine.overview, "");
  const data = overview.data;

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Home</h1>
          <p>{data ? urgentHeadline(data.urgent) : "Loading…"}</p>
        </div>
        <a className="button button-primary" href="#/runs">
          Start a run
        </a>
      </header>

      {overview.error && <Notice tone="critical">The engine could not be reached: {overview.error}</Notice>}

      {data && (
        <>
          <Section title="Needs you">
            <UrgentList items={data.urgent} />
          </Section>

          <Section title="Work by stage" aside={<span className="muted small">Updated {timeAgo(data.generatedAt)}</span>}>
            <StageBoard stages={data.stages} />
          </Section>

          <Section title="Agents">
            <AgentActivityList agents={data.agents} />
          </Section>

          {data.recentlyFinished.length > 0 && (
            <Section title="Recently finished">
              <ul className="stack" style={{ listStyle: "none", padding: 0, margin: 0 }}>
                {data.recentlyFinished.map((run) => (
                  <li key={run.runId} className="row small">
                    <a href={`#/runs/${run.runId}`}>{run.workLabel}</a>
                    <span className="muted">
                      {run.state} · {timeAgo(run.updatedAt)}
                    </span>
                  </li>
                ))}
              </ul>
            </Section>
          )}
        </>
      )}
    </>
  );
}
