import { useEffect, useRef, useState } from "react";
import { FeatureDisabledError, loadGoals, runGoal } from "./api";
import type { Goal, Report } from "./api";

type Catalog = { kind: "loading" | "disabled" | "error" } | { kind: "ready"; goals: Goal[] };
type Run = { kind: "idle" } | { kind: "running" } | { kind: "error" } | { kind: "done"; report: Report };

export function App() {
  const [catalog, setCatalog] = useState<Catalog>({ kind: "loading" });
  const [selected, select] = useState("");
  const [run, setRun] = useState<Run>({ kind: "idle" });
  const [revision, refresh] = useState(0);
  const activeRun = useRef<AbortController>(null);

  useEffect(() => {
    const request = new AbortController();
    void loadGoals(request.signal).then(
      (goals) => {
        if (!request.signal.aborted) setCatalog({ kind: "ready", goals });
      },
      (error: unknown) => {
        if (request.signal.aborted) return;
        setCatalog({ kind: error instanceof FeatureDisabledError ? "disabled" : "error" });
      },
    );

    return () => {
      request.abort();
      activeRun.current?.abort();
    };
  }, [revision]);

  const goal = chooseGoal(catalog, selected);

  function checkAgain() {
    setCatalog({ kind: "loading" });
    setRun({ kind: "idle" });
    refresh((value) => value + 1);
  }

  async function checkGoal(id: string) {
    const request = new AbortController();
    activeRun.current?.abort();
    activeRun.current = request;
    setRun({ kind: "running" });

    try {
      const report = await runGoal(id, request.signal);
      if (!request.signal.aborted) setRun({ kind: "done", report });
    } catch (error) {
      if (request.signal.aborted) return;
      if (error instanceof FeatureDisabledError) {
        setCatalog({ kind: "disabled" });
        setRun({ kind: "idle" });
        return;
      }
      setRun({ kind: "error" });
    }
  }

  return (
    <>
      <header className="masthead">
        <div className="frame"><Brand /> <span>TokyoWS</span></div>
      </header>
      <main className="frame">
        <section className="intro" aria-labelledby="title">
          <h1 id="title">Goal Tracker</h1>
          <p>Pick a sample goal and run a check to see what’s ready and what to do next.</p>
        </section>

        {catalog.kind === "loading" && <p className="panel" role="status">Loading sample goals…</p>}
        {catalog.kind === "disabled" && (
          <Status title="Goal checks are turned off" action={checkAgain} />
        )}
        {catalog.kind === "error" && (
          <Status title="Couldn’t load sample goals" action={checkAgain} />
        )}
        {catalog.kind === "ready" && goal && (
          <div className="workspace">
            <section className="panel samples" aria-labelledby="samples">
              <h2 id="samples">Sample goals</h2>
              <div className="sample-list">
                {catalog.goals.map((sample) => (
                  <button className="sample" key={sample.id} type="button"
                    aria-pressed={sample.id === goal.id} disabled={run.kind === "running"}
                    onClick={() => { select(sample.id); setRun({ kind: "idle" }); }}>
                    <strong>{sample.title}</strong><small>{sample.summary}</small>
                  </button>
                ))}
              </div>
            </section>
            <section className="panel goal" aria-labelledby="goal">
              <h2 id="goal">{goal.title}</h2>
              <Progress goal={goal} />
              <button className="primary" type="button" disabled={run.kind === "running"}
                onClick={() => { void checkGoal(goal.id); }}>
                {run.kind === "running" ? "Checking…" : "Run goal check"}
              </button>
            </section>
            <section className="panel report" aria-labelledby="report" aria-live="polite">
              <h2 id="report">Check results</h2>
              <RunResult run={run} />
            </section>
          </div>
        )}
        {catalog.kind === "ready" && !goal && <p className="panel">There are no sample goals.</p>}
      </main>
    </>
  );
}

function chooseGoal(catalog: Catalog, selected: string): Goal | undefined {
  if (catalog.kind !== "ready") return undefined;
  return catalog.goals.find((goal) => goal.id === selected) ?? catalog.goals[0];
}

function Status({ title, action }: { title: string; action: () => void }) {
  return (
    <section className="panel message">
      <h2 role="status">{title}</h2>
      <button type="button" className="outline" onClick={action}>Check again</button>
    </section>
  );
}

function Progress({ goal }: { goal: Goal }) {
  const completed = goal.milestones.filter((milestone) => milestone.complete).length;
  return (
    <>
      <div className="progress">
        <span id="progress-label">Milestones</span>
        <span>{completed} of {goal.milestones.length} complete</span>
      </div>
      <progress aria-labelledby="progress-label" value={completed} max={goal.milestones.length || 1} />
      <ul className="milestones">
        {goal.milestones.map((milestone) => (
          <li key={milestone.title}>
            <span className="marker" aria-hidden="true">{milestone.complete ? "✓" : "○"}</span>
            {milestone.title}
            <small>{milestone.complete ? "Complete" : "To do"}</small>
          </li>
        ))}
      </ul>
    </>
  );
}

function RunResult({ run }: { run: Run }) {
  if (run.kind === "idle") return <p>Run a check to see your results here.</p>;
  if (run.kind === "running") return <p>Checking the selected goal…</p>;
  if (run.kind === "error") return <p>Couldn’t complete the check. Try again.</p>;

  return (
    <>
      <p className={run.report.passed ? "outcome passed" : "outcome needs-work"}>
        {run.report.passed ? "All checks passed" : "Needs attention"}
      </p>
      <ol className="checks">
        {run.report.steps.map((step) => (
          <li key={step.key}>
            <strong>{step.label}</strong>
            <span>{step.result.detail}</span>
            <small>{step.result.passed ? "Passed" : "Stopped"}</small>
          </li>
        ))}
      </ol>
    </>
  );
}

function Brand() {
  return (
    <svg viewBox="0 0 28 28" width="28" height="28" fill="none" aria-hidden="true">
      <rect x="1" y="1" width="26" height="26" rx="8" fill="currentColor" />
      <path d="M7 17l4 4 10-13M7 11h6" stroke="#172e29" strokeWidth="2"
        strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}
