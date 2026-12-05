import { FeaturePage } from "./FeaturePage";
import { useAction } from "./resource";
import { loadPool, saveCandidate } from "./workbench-api";
import type { PoolView } from "./workbench-api";

export function PoolPage() {
  return <FeaturePage title="Pool" load={loadPool}>
    {(pool, refresh) => <PoolEditor pool={pool} refresh={refresh} />}
  </FeaturePage>;
}

function PoolEditor({ pool, refresh }: { pool: PoolView; refresh: () => void }) {
  const { submit, busy, problem } = useAction(refresh);
  const selected = pool.candidates.find((candidate) => candidate.key === pool.selected);
  return (
    <section className="panel" aria-label="Routing preview">
      <h2>Replay pool · Revision {pool.revision}</h2>
      <p role="status">{selected ? "Next route: " + selected.label : "No replay route is available."}</p>
      <ol className="checks">
        {pool.candidates.map((candidate) => (
          <li key={candidate.key}>
            <strong>{candidate.label}</strong>
            <span>{candidate.available ? "Available" : "Unavailable"}</span>
            <button className="text-button" type="button" disabled={busy} aria-label={"Toggle " + candidate.label}
              onClick={() => { void submit((signal) => saveCandidate(candidate.key, pool.revision, !candidate.available, signal)); }}>
              {candidate.available ? "Take offline" : "Make available"}
            </button>
          </li>
        ))}
      </ol>
      {problem && <p role="status">{problem}</p>}
    </section>
  );
}
