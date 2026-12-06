import { useState } from "react";
import { engine } from "../../engine-client/client";
import type { DoctorCheck } from "../../engine-client/types";
import { usePolling } from "../../engine-client/usePolling";
import { Button, Empty, Notice, Section, Tag } from "../../ui/controls";
import type { Tone } from "../../ui/controls";
import { clock } from "../../ui/format";
import { ProjectSettings } from "../projects/ProjectSettings";

const tone: Record<DoctorCheck["status"], Tone> = { Ok: "good", Warning: "warning", Error: "critical" };

export function SettingsPage() {
  const [tab, setTab] = useState<"project" | "checks">("project");
  return (
    <div className="stack">
      <header className="page-header">
        <div>
          <h1>Settings</h1>
          <p>The project’s repositories, work items, and connections, plus checks for the tools this project needs.</p>
        </div>
      </header>
      <div className="row" role="tablist">
        <Button role="tab" aria-selected={tab === "project"} variant={tab === "project" ? "primary" : "secondary"} onClick={() => { setTab("project"); }}>Project</Button>
        <Button role="tab" aria-selected={tab === "checks"} variant={tab === "checks" ? "primary" : "secondary"} onClick={() => { setTab("checks"); }}>Checks</Button>
      </div>
      {tab === "project" ? <ProjectSettings /> : <DoctorChecks />}
    </div>
  );
}

function DoctorChecks() {
  const report = usePolling(engine.doctor, "", 60000);
  return (
    <div className="stack">
      <div><Button onClick={report.refresh}>Check again</Button></div>
      {report.error && <Notice tone="serious">Couldn’t run the checks: {report.error}</Notice>}
      {report.data && (
        <Section title={report.data.ready ? "Ready to run work" : "Needs attention"} aside={<span className="muted small">Checked {clock(report.data.checkedAt)}</span>}>
          {report.data.checks.length === 0 ? <Empty>No checks ran.</Empty> : <Checks checks={report.data.checks} />}
        </Section>
      )}
    </div>
  );
}

function Checks({ checks }: { checks: DoctorCheck[] }) {
  return (
    <table className="table">
      <thead>
        <tr><th>Area</th><th>Check</th><th>Status</th><th>Details</th></tr>
      </thead>
      <tbody>
        {checks.map((check) => (
          <tr key={`${check.category}/${check.name}`}>
            <td>{check.category}</td>
            <td>{check.name}</td>
            <td><Tag tone={tone[check.status]}>{check.status}</Tag></td>
            <td>{check.message}{check.action && <div className="muted small">{check.action}</div>}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
