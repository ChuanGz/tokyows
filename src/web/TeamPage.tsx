import { FeaturePage } from "./FeaturePage";
import { useAction } from "./resource";
import { assignSeat, loadTeam } from "./workbench-api";
import type { TeamRoster } from "./workbench-api";

export function TeamPage() {
  return <FeaturePage title="Team" load={loadTeam}>
    {(roster, refresh) => <TeamRosterEditor roster={roster} refresh={refresh} />}
  </FeaturePage>;
}

function TeamRosterEditor({ roster, refresh }: { roster: TeamRoster; refresh: () => void }) {
  const { submit, busy, problem } = useAction(refresh);
  return (
    <section className="panel" aria-label="Team roster">
      <h2>Sample roster · Revision {roster.revision}</h2>
      <ul className="checks">
        {roster.seats.map((seat) => (
          <li key={seat.key}>
            <strong>{seat.role}</strong>
            <span>{seat.assignment === "primary" ? "Primary seat" : "Backup seat"}</span>
            <button className="text-button" type="button" disabled={busy} aria-label={"Switch " + seat.role + " seat"}
              onClick={() => { void submit((signal) => assignSeat(seat.key, roster.revision, seat.assignment === "primary" ? "backup" : "primary", signal)); }}>
              {seat.assignment === "primary" ? "Assign backup" : "Assign primary"}
            </button>
          </li>
        ))}
      </ul>
      {problem && <p role="status">{problem}</p>}
    </section>
  );
}
