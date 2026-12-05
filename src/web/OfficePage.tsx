import { lazy, Suspense, useState } from "react";
import { FeaturePage } from "./FeaturePage";
import { loadOffice } from "./workbench-api";
import type { OfficeStation, OfficeView } from "./workbench-api";

const OfficeScene = lazy(() => import("./OfficeScene"));

const labels: Record<OfficeStation["state"], string> = {
  idle: "Idle",
  waiting: "Waiting for approval",
  blocked: "Blocked",
  complete: "Completed",
  closed: "Closed",
};

export function OfficePage() {
  return <FeaturePage title="Office 3D" load={loadOffice}>
    {(office) => <OfficeFloor office={office} />}
  </FeaturePage>;
}

function OfficeFloor({ office }: { office: OfficeView }) {
  const [focus, choose] = useState("");
  const [angle, rotate] = useState(0);
  const selected = office.stations.find((station) => station.key === focus) ??
    office.stations.find((station) => station.state === "waiting" || station.state === "blocked") ??
    office.stations[0];

  return (
    <div className="two-panel office-floor">
      <section className="panel" aria-label="Workstations">
        <h2>Workstations</h2>
        <div className="sample-list">
          {office.stations.map((station) => (
            <button className="sample" type="button" key={station.key} aria-pressed={station.key === selected?.key}
              onClick={() => { choose(station.key); }}>
              <strong>{station.role} · {station.assignment}</strong>
              <small>{labels[station.state]}</small>
              {station.work && <small>{station.work}</small>}
            </button>
          ))}
        </div>
      </section>
      <section className="panel" aria-label="Office floor">
        <Suspense fallback={<p role="status">Loading the 3D floor…</p>}>
          <OfficeScene stations={office.stations} focus={selected?.key} angle={angle} />
        </Suspense>
        <div className="actions">
          <button className="outline" type="button" onClick={() => { rotate((value) => value - Math.PI / 4); }}>Rotate left</button>
          <button className="outline" type="button" onClick={() => { rotate((value) => value + Math.PI / 4); }}>Rotate right</button>
        </div>
      </section>
    </div>
  );
}
