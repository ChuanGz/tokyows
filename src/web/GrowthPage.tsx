import { useState } from "react";
import { FeaturePage } from "./FeaturePage";
import { useAction } from "./resource";
import { draftGrowth, loadGrowth, reviewGrowth } from "./workbench-api";
import type { GrowthView } from "./workbench-api";

export function GrowthPage() {
  return <FeaturePage title="Growth" load={loadGrowth}>
    {(growth, refresh) => <GrowthBoard growth={growth} refresh={refresh} />}
  </FeaturePage>;
}

function GrowthBoard({ growth, refresh }: { growth: GrowthView; refresh: () => void }) {
  const { submit, busy, problem } = useAction(refresh);
  const [selected, setSelected] = useState("");
  const [change, setChange] = useState("");
  const source = growth.sources.find((item) => item.runId === selected) ?? growth.sources[0];

  return (
    <div className="two-panel">
      <section className="panel" aria-label="New proposal">
        <h2>Propose an improvement</h2>
        {source ? (
          <form className="proposal-form" onSubmit={(event) => {
            event.preventDefault();
            void submit((signal) => draftGrowth(source.runId, change, signal));
          }}>
            <label htmlFor="growth-source">Recorded evidence</label>
            <select id="growth-source" value={source.runId} onChange={(event) => { setSelected(event.target.value); }}>
              {growth.sources.map((item) => <option key={item.runId} value={item.runId}>{item.title}</option>)}
            </select>
            <p>{source.evidence}</p>
            <label htmlFor="growth-change">Change to try</label>
            <textarea id="growth-change" rows={3} maxLength={300} value={change}
              onChange={(event) => { setChange(event.target.value); }} />
            <button className="primary" type="submit" disabled={busy || !change.trim()}>Save proposal</button>
          </form>
        ) : <p>Complete a run with a failed verification to propose an improvement.</p>}
        {problem && <p role="status">{problem}</p>}
      </section>
      <section className="panel" aria-label="Proposals">
        <h2>Proposals</h2>
        {growth.proposals.length === 0 && <p>Proposals appear here for review.</p>}
        <ol className="checks">
          {growth.proposals.map((proposal) => (
            <li key={proposal.id}>
              <strong>{proposal.change}</strong>
              <span>{proposal.source.title}</span>
              <small>Attempt {proposal.source.attemptId}</small>
              {proposal.accepted === null ? (
                <div className="actions">
                  <button className="outline" type="button" disabled={busy}
                    onClick={() => { void submit((signal) => reviewGrowth(proposal.id, true, signal)); }}>Accept proposal</button>
                  <button className="outline" type="button" disabled={busy}
                    onClick={() => { void submit((signal) => reviewGrowth(proposal.id, false, signal)); }}>Reject proposal</button>
                </div>
              ) : <small>{proposal.accepted ? "Accepted" : "Rejected"}</small>}
            </li>
          ))}
        </ol>
      </section>
    </div>
  );
}
