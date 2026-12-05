import { FeaturePage } from "./FeaturePage";
import { useAction } from "./resource";
import { loadFlow, saveFlow } from "./workbench-api";
import type { FlowView } from "./workbench-api";

export function FlowPage() {
  return <FeaturePage title="Flow" load={loadFlow}>
    {(flow, refresh) => <FlowEditor flow={flow} refresh={refresh} />}
  </FeaturePage>;
}

function FlowEditor({ flow, refresh }: { flow: FlowView; refresh: () => void }) {
  const { submit, busy, problem } = useAction(refresh);
  return (
    <section className="panel" aria-label="Active workflow">
      <h2>Active workflow · Revision {flow.revision}</h2>
      <ol className="checks">
        {flow.steps.map((step) => (
          <li key={step.key}>
            <strong>{step.label}</strong>
            {step.approvalAfter && <small>Operator approval required before continuing</small>}
          </li>
        ))}
      </ol>
      <button className="outline" type="button" disabled={busy}
        onClick={() => { void submit((signal) => saveFlow(flow.revision, !flow.feedback, signal)); }}>
        {flow.feedback ? "Skip feedback for new runs" : "Include feedback for new runs"}
      </button>
      {problem && <p role="status">{problem}</p>}
    </section>
  );
}
