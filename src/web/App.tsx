import { useEffect, useRef, useState } from "react";
import { decideRun, FeatureDisabledError, loadSamples, startRun } from "./api";
import type { Report, RunState, Sample, WorkflowRun } from "./api";

type Catalog = { kind: "loading" | "disabled" | "error" } | { kind: "ready"; samples: Sample[] };

const resultLabels: Record<RunState, string> = {
  awaitingApproval: "Waiting for plan approval",
  passed: "Workflow complete",
  stopped: "Workflow stopped",
  rejected: "Plan rejected",
};

export function App() {
  const [catalog, setCatalog] = useState<Catalog>({ kind: "loading" });
  const [revision, refresh] = useState(0);

  useEffect(() => {
    const request = new AbortController();
    void loadSamples(request.signal).then(
      (samples) => {
        if (!request.signal.aborted) setCatalog({ kind: "ready", samples });
      },
      (error: unknown) => {
        if (request.signal.aborted) return;
        setCatalog({ kind: error instanceof FeatureDisabledError ? "disabled" : "error" });
      },
    );
    return () => { request.abort(); };
  }, [revision]);

  function checkAgain() {
    setCatalog({ kind: "loading" });
    refresh((value) => value + 1);
  }

  return (
    <>
      <header className="masthead">
        <div className="frame"><Brand /> <span>TokyoWS</span></div>
      </header>
      <main className="frame">
        <section className="intro" aria-labelledby="title">
          <h1 id="title">Agent Workflow Playground</h1>
          <p>Pick a work item, review the plan, and follow the workflow. The playground replays recorded sample results.</p>
        </section>

        {catalog.kind === "loading" && <p className="panel" role="status">Loading work items…</p>}
        {catalog.kind === "disabled" && <Status title="Workflow playground is turned off" action={checkAgain} />}
        {catalog.kind === "error" && <Status title="Couldn’t load work items" action={checkAgain} />}
        {catalog.kind === "ready" && (
          <Playground samples={catalog.samples} onDisabled={() => { setCatalog({ kind: "disabled" }); }} />
        )}
      </main>
    </>
  );
}

function Playground({ samples, onDisabled }: { samples: Sample[]; onDisabled: () => void }) {
  const [selected, select] = useState("");
  const [run, setRun] = useState<WorkflowRun | null>(null);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const active = useRef<AbortController>(null);
  useEffect(() => () => { active.current?.abort(); }, []);

  const sample = samples.find((item) => item.id === selected) ?? samples[0];
  const gate = run?.report.gate;
  if (!sample) return <p className="panel">There are no sample work items.</p>;

  async function perform(action: (signal: AbortSignal) => Promise<WorkflowRun>) {
    const request = new AbortController();
    active.current?.abort();
    active.current = request;
    setBusy(true);
    setFailed(false);
    try {
      const result = await action(request.signal);
      if (!request.signal.aborted) setRun(result);
    } catch (error) {
      if (request.signal.aborted) return;
      if (error instanceof FeatureDisabledError) {
        onDisabled();
        return;
      }
      setFailed(true);
    } finally {
      if (!request.signal.aborted) setBusy(false);
    }
  }

  function selectSample(id: string) {
    select(id);
    setRun(null);
    setFailed(false);
  }

  return (
    <div className="workspace">
      <section className="panel samples" aria-labelledby="samples">
        <h2 id="samples">Sample work items</h2>
        <div className="sample-list">
          {samples.map((item) => (
            <button className="sample" key={item.id} type="button" aria-pressed={item.id === sample.id}
              disabled={busy} onClick={() => { selectSample(item.id); }}>
              <strong>{item.title}</strong><small>{item.project}</small>
            </button>
          ))}
        </div>
      </section>
      <section className="panel work-item" aria-labelledby="work-item">
        <p className="project">{sample.project}</p>
        <h2 id="work-item">{sample.title}</h2>
        <p className="request">{sample.request}</p>
        <button className="primary" type="button" disabled={busy || Boolean(gate)}
          onClick={() => { void perform((signal) => startRun(sample.id, signal)); }}>
          Start workflow
        </button>
      </section>
      <section className="panel report" aria-labelledby="report" aria-busy={busy}>
        <h2 id="report">Run timeline</h2>
        <RunTimeline report={run?.report} busy={busy} failed={failed} />
        {run && gate && (
          <div className="actions">
            <button className="primary" type="button" disabled={busy}
              onClick={() => { void perform((signal) => decideRun(run.id, gate, true, signal)); }}>
              Approve plan
            </button>
            <button className="outline" type="button" disabled={busy}
              onClick={() => { void perform((signal) => decideRun(run.id, gate, false, signal)); }}>
              Reject plan
            </button>
          </div>
        )}
      </section>
    </div>
  );
}

function Status({ title, action }: { title: string; action: () => void }) {
  return (
    <section className="panel message">
      <h2 role="status">{title}</h2>
      <button type="button" className="outline" onClick={action}>Check again</button>
    </section>
  );
}

function RunTimeline({ report, busy, failed }: { report: Report | undefined; busy: boolean; failed: boolean }) {
  if (!report && !busy && !failed) return <p>Start a workflow to see its stages here.</p>;
  return (
    <div aria-live="polite">
      {busy && <p>Running the next stages…</p>}
      {failed && <p>Couldn’t complete the request. Try again.</p>}
      {report && <RunResult report={report} />}
    </div>
  );
}

function RunResult({ report }: { report: Report }) {
  const outcomeClass = report.state === "passed" ? "outcome passed" : "outcome needs-work";
  return (
    <>
      <p className={outcomeClass} role="status">{resultLabels[report.state]}</p>
      <ol className="checks">
        {report.steps.map((step) => (
          <li key={step.key}>
            <strong>{step.label}</strong>
            <span>{step.result.detail}</span>
            <small>{step.result.passed ? "Completed" : "Stopped"}</small>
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
