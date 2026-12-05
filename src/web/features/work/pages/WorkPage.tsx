import { useEffect, useRef, useState } from "react";
import { engine } from "../../../engine-client/client";
import type { DropPlanEntry, RefinementRecord, RunRecord, SprintBoard, SprintIssue, VersionResult, DropPlan } from "../../../engine-client/types";
import type { Tone } from "../../../ui/controls";
import { usePolling } from "../../../engine-client/usePolling";
import { Button, Empty, Notice, Section, Tag } from "../../../ui/controls";
import { duration, splitList, timeAgo } from "../../../ui/format";
import { barSpan, nextToStart, planProblems, removeEntry, sprintDays, startOrder, upsertEntry, verdictTone } from "../state/planDraft";

const AUTOSAVE_MS = 1200;

export function WorkPage() {
  const sprints = usePolling(engine.sprints, "", 60000);
  const [sprintKey, setSprintKey] = useState<string>();
  const firstKey = sprints.data?.sprints[0] ? `${sprints.data.sprints[0].source}:${sprints.data.sprints[0].id}` : undefined;
  const key = sprintKey ?? firstKey;

  if (sprints.error) return <Notice tone="critical">{sprints.error}</Notice>;
  if (!sprints.data) return <p className="muted">Loading…</p>;

  return (
    <>
      <header className="page-header">
        <div>
          <h1>Work</h1>
          <p>Check tickets before the team starts, plan the sprint, and start runs in dependency order.</p>
        </div>
        <div className="row">
          <select aria-label="Sprint" value={key ?? ""} onChange={(event) => { setSprintKey(event.target.value); }}>
            {sprints.data.sprints.map((sprint) => (
              <option key={`${sprint.source}:${sprint.id}`} value={`${sprint.source}:${sprint.id}`}>
                {sprint.name} ({sprint.source}, {sprint.state})
              </option>
            ))}
          </select>
        </div>
      </header>
      {sprints.data.unavailable.map((reason) => (
        <Notice key={reason} tone="info">
          Not available: {reason}
        </Notice>
      ))}
      {key ? <Board key={key} sprintKey={key} /> : <Empty>No active or upcoming sprint in any connected source.</Empty>}
    </>
  );
}

function Board({ sprintKey }: { sprintKey: string }) {
  const board = usePolling(() => engine.sprintBoard(sprintKey), sprintKey, 5000);
  const runs = usePolling(engine.runs, "", 15000);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [model, setModel] = useState("");
  const [open, setOpen] = useState<string>();
  const [notice, setNotice] = useState<{ tone: "good" | "warning" | "critical"; text: string }>();

  if (board.error) return <Notice tone="critical">{board.error}</Notice>;
  if (!board.data) return <p className="muted">Loading the sprint…</p>;
  const data = board.data;
  const latest = new Map(data.refinements.map((record) => [record.issueKey, record]));
  const runFor = new Map((runs.data ?? []).filter((run) => run.workItem.reference.source === data.sprint.source).map((run) => [run.workItem.reference.key, run]));

  const onRefine = async () => {
    const outcome = await engine.refine(data.sprint.source, [...selected], model);
    setNotice({ tone: outcome.succeeded ? "good" : "critical", text: [outcome.message, ...outcome.problems].join(" ") });
    if (outcome.succeeded) {
      setSelected(new Set());
      board.refresh();
    }
  };

  const onStart = async (issueKey: string) => {
    const outcome = await engine.startRun(data.sprint.source, issueKey);
    setNotice({ tone: outcome.succeeded ? "good" : "critical", text: outcome.message });
    if (outcome.succeeded && outcome.runId) window.location.hash = `#/runs/${outcome.runId}`;
  };

  const toggle = (issueKey: string) => {
    const next = new Set(selected);
    if (next.has(issueKey)) next.delete(issueKey);
    else next.add(issueKey);
    setSelected(next);
  };

  const start = (issueKey: string) => { void onStart(issueKey); };
  const openRecord = open ? latest.get(open) : undefined;

  return (
    <>
      {notice && <Notice tone={notice.tone}>{notice.text}</Notice>}
      <Section
        title={`Refinement · ${data.sprint.name}`}
        aside={
          <div className="row">
            <input className="input" placeholder="Model (optional)" aria-label="Model override" value={model} onChange={(event) => { setModel(event.target.value); }} />
            <Button variant="primary" onClick={() => { void onRefine(); }} disabled={selected.size === 0}>
              Refine {selected.size > 0 ? selected.size : ""} selected
            </Button>
          </div>
        }
      >
        <table className="table card" style={{ padding: 0 }}>
          <thead>
            <tr>
              <th />
              <th>Ticket</th>
              <th>Type</th>
              <th>Assignee</th>
              <th>Refinement</th>
              <th>Run</th>
            </tr>
          </thead>
          <tbody>
            {data.issues.map((issue) => (
              <IssueRow
                key={issue.reference.key}
                issue={issue}
                record={latest.get(issue.reference.key)}
                run={runFor.get(issue.reference.key)}
                selected={selected.has(issue.reference.key)}
                onToggle={() => { toggle(issue.reference.key); }}
                onOpen={() => { setOpen(open === issue.reference.key ? undefined : issue.reference.key); }}
                onStart={() => { start(issue.reference.key); }}
              />
            ))}
          </tbody>
        </table>
        {openRecord && <RefinementDetail record={openRecord} onClose={() => { setOpen(undefined); }} />}
      </Section>

      <DropPlanEditor board={data} started={new Set(runFor.keys())} onStart={start} onSaved={board.refresh} />
    </>
  );
}

function recordTone(record: RefinementRecord): Tone {
  return record.state === "Failed" ? "critical" : verdictTone(record.verdict);
}

function IssueRow({ issue, record, run, selected, onToggle, onOpen, onStart }: {
  issue: SprintIssue;
  record: RefinementRecord | undefined;
  run: RunRecord | undefined;
  selected: boolean;
  onToggle: () => void;
  onOpen: () => void;
  onStart: () => void;
}) {
  const issueKey = issue.reference.key;
  return (
    <tr>
      <td>
        <input type="checkbox" aria-label={`Select ${issueKey}`} checked={selected} onChange={onToggle} />
      </td>
      <td>
        <span className="strong">{issueKey}</span> {issue.title}
        {issue.blockedBy.length > 0 && <span className="muted small"> · blocked by {issue.blockedBy.join(", ")}</span>}
      </td>
      <td className="small">{issue.issueType ?? "—"}</td>
      <td className="small">{issue.assignee ?? "—"}</td>
      <td>
        {record ? (
          <Button variant="ghost" onClick={onOpen}>
            <Tag tone={recordTone(record)}>{record.state === "Completed" ? record.verdict : record.state}</Tag>
          </Button>
        ) : (
          <span className="muted small">Not refined</span>
        )}
      </td>
      <td>
        <RunCell run={run} ready={record?.verdict === "ready"} onStart={onStart} />
      </td>
    </tr>
  );
}

function RunCell({ run, ready, onStart }: { run: RunRecord | undefined; ready: boolean; onStart: () => void }) {
  if (run) return <a href={`#/runs/${run.id}`}>{run.state}</a>;
  if (ready) return <Button onClick={onStart}>Start run</Button>;
  return <span className="muted small">—</span>;
}

function findingTone(severity: string): Tone {
  if (severity === "high") return "critical";
  return severity === "medium" ? "warning" : "neutral";
}

function RefinementDetail({ record, onClose }: { record: RefinementRecord; onClose: () => void }) {
  return (
    <article className="card stack" style={{ marginTop: "1rem" }}>
      <div className="spread">
        <div>
          <span className="strong">{record.issueKey}</span> <Tag tone={verdictTone(record.verdict)}>{record.verdict ?? record.state}</Tag>{" "}
          <span className="muted small">
            {record.model} ({record.effort}) · {timeAgo(record.createdAt)}
            {record.durationMs !== null && ` · ${duration(record.durationMs)}`}
          </span>
        </div>
        <Button variant="ghost" onClick={onClose}>
          Close
        </Button>
      </div>
      {record.error && <Notice tone="critical">{record.error}</Notice>}
      <ResearchLine record={record} />
      {record.report && <RefinementReport report={record.report} />}
    </article>
  );
}

function ResearchLine({ record }: { record: RefinementRecord }) {
  const research = record.research;
  if (!research) return null;
  return (
    <p className="muted small">
      Research: {research.provenance === "searched" ? `used ${research.sources.join("; ")}` : `none (${research.reason ?? "no source"})`}
    </p>
  );
}

function ListBlock({ title, items }: { title: string; items: string[] }) {
  if (items.length === 0) return null;
  return (
    <>
      <h3>{title}</h3>
      <ul>
        {items.map((item) => (
          <li key={item}>{item}</li>
        ))}
      </ul>
    </>
  );
}

function RefinementReport({ report }: { report: NonNullable<RefinementRecord["report"]> }) {
  return (
    <>
      <p>{report.summary}</p>
      {report.findings.length > 0 && (
        <ul>
          {report.findings.map((finding, index) => (
            <li key={index}>
              <Tag tone={findingTone(finding.severity)}>{finding.category}</Tag> {finding.text}
            </li>
          ))}
        </ul>
      )}
      <ListBlock title="Questions for the PO" items={report.questionsForPo} />
      <ListBlock title="Suggested acceptance criteria" items={report.suggestedCriteria} />
    </>
  );
}

function failedSave(outcome: VersionResult<DropPlan>): { tone: "warning" | "critical"; text: string } {
  if (outcome.error === "Conflict") return { tone: "warning", text: outcome.message };
  return { tone: "critical", text: [outcome.message, ...outcome.problems].join(" ") };
}

function DropPlanEditor({ board, started, onStart, onSaved }: { board: SprintBoard; started: Set<string>; onStart: (issueKey: string) => void; onSaved: () => void }) {
  const [entries, setEntries] = useState<DropPlanEntry[]>(board.plan.entries);
  const [revision, setRevision] = useState(board.plan.revision);
  const [status, setStatus] = useState<{ tone: "good" | "warning" | "critical" | "info"; text: string }>();
  const [conflict, setConflict] = useState(false);
  const pending = useRef(false);
  const latestRevision = useRef(revision);
  useEffect(() => { latestRevision.current = revision; });

  useEffect(() => {
    if (!pending.current && board.plan.revision !== latestRevision.current) {
      setEntries(board.plan.entries);
      setRevision(board.plan.revision);
    }
  }, [board.plan.revision, board.plan.entries]);

  const issueKeys = board.issues.map((issue) => issue.reference.key);
  const problems = planProblems(entries, issueKeys);
  const blocked = conflict || problems.length > 0;
  const sprintKey = board.plan.sprintKey;

  useEffect(() => {
    if (!pending.current || blocked) return;
    const save = async () => {
      setStatus({ tone: "info", text: "Saving…" });
      const outcome: VersionResult<DropPlan> = await engine.saveDropPlan(sprintKey, revision, entries);
      if (outcome.succeeded && outcome.value) {
        pending.current = false;
        setRevision(outcome.value.revision);
        setStatus({ tone: "good", text: `Saved revision ${String(outcome.value.revision)}.` });
        onSaved();
        return;
      }
      if (outcome.error === "Conflict") setConflict(true);
      setStatus(failedSave(outcome));
    };
    const timer = window.setTimeout(() => { void save(); }, AUTOSAVE_MS);
    return () => { window.clearTimeout(timer); };
  }, [entries, blocked, sprintKey, revision, onSaved]);

  const edit = (next: DropPlanEntry[]) => {
    pending.current = true;
    setEntries(next);
  };

  const reload = () => {
    pending.current = false;
    setConflict(false);
    setEntries(board.plan.entries);
    setRevision(board.plan.revision);
    setStatus(undefined);
  };

  const days = sprintDays(board.sprint);
  const order = startOrder(entries) ?? [];
  const next = nextToStart(order, board.refinements, started);
  const unplanned = board.issues.filter((issue) => !entries.some((entry) => entry.issueKey === issue.reference.key));

  return (
    <Section
      title={`Drop Plan · revision ${String(revision)}`}
      aside={
        <div className="row">
          {status && <Tag tone={status.tone}>{status.text}</Tag>}
          {conflict && <Button onClick={reload}>Reload the latest plan</Button>}
          {next && (
            <Button variant="primary" onClick={() => { onStart(next); }}>
              Start next: {next}
            </Button>
          )}
        </div>
      }
    >
      {problems.map((problem) => (
        <Notice key={problem} tone="warning">
          {problem} Not saved until fixed.
        </Notice>
      ))}
      {board.warnings.map((warning) => (
        <Notice key={`${warning.issueKey}-${warning.kind}-${warning.message}`} tone={warning.kind === "stale" ? "warning" : "info"}>
          {warning.message}
        </Notice>
      ))}
      <div className="card" style={{ overflowX: "auto" }}>
        <div style={{ display: "grid", gridTemplateColumns: `16rem repeat(${String(days.length)}, minmax(2.2rem, 1fr))`, gap: "2px", alignItems: "center" }}>
          <div className="muted small">Order · ticket</div>
          {days.map((day) => (
            <div key={day} className="muted small" style={{ textAlign: "center" }}>
              {day.slice(8)}
            </div>
          ))}
          {order.map((issueKey, index) => {
            const entry = entries.find((candidate) => candidate.issueKey === issueKey);
            if (!entry) return null;
            return (
              <PlanRow key={issueKey} index={index} entry={entry} span={barSpan(entry, days)} days={days.length} onChange={(change) => { edit(upsertEntry(entries, issueKey, change)); }} onRemove={() => { edit(removeEntry(entries, issueKey)); }} />
            );
          })}
        </div>
      </div>
      {unplanned.length > 0 && (
        <div className="row small" style={{ marginTop: "0.75rem" }}>
          <span className="muted">Not planned:</span>
          {unplanned.map((issue) => (
            <Button key={issue.reference.key} variant="ghost" onClick={() => { edit(upsertEntry(entries, issue.reference.key, { assignee: issue.assignee, dependsOn: issue.blockedBy.filter((key) => issueKeys.includes(key)) })); }}>
              + {issue.reference.key}
            </Button>
          ))}
        </div>
      )}
    </Section>
  );
}

function PlanRow({
  index,
  entry,
  span,
  days,
  onChange,
  onRemove,
}: {
  index: number;
  entry: DropPlanEntry;
  span: { from: number; to: number } | null;
  days: number;
  onChange: (change: Partial<DropPlanEntry>) => void;
  onRemove: () => void;
}) {
  return (
    <>
      <div className="stack small" style={{ gap: "0.25rem" }}>
        <div className="spread">
          <span className="strong">
            {index + 1}. {entry.issueKey}
          </span>
          <Button variant="ghost" onClick={onRemove} aria-label={`Remove ${entry.issueKey}`}>
            ×
          </Button>
        </div>
        <div className="row">
          <input type="date" aria-label={`${entry.issueKey} start`} value={entry.start ?? ""} onChange={(event) => { onChange({ start: event.target.value || null }); }} />
          <input type="date" aria-label={`${entry.issueKey} end`} value={entry.end ?? ""} onChange={(event) => { onChange({ end: event.target.value || null }); }} />
        </div>
        <input className="input" placeholder="Assignee" aria-label={`${entry.issueKey} assignee`} value={entry.assignee ?? ""} onChange={(event) => { onChange({ assignee: event.target.value || null }); }} />
        <input
          className="input"
          placeholder="Depends on (keys)"
          aria-label={`${entry.issueKey} depends on`}
          value={entry.dependsOn.join(", ")}
          onChange={(event) => { onChange({ dependsOn: splitList(event.target.value) }); }}
        />
      </div>
      <div style={{ gridColumn: `2 / span ${String(days)}`, display: "grid", gridTemplateColumns: `repeat(${String(days)}, 1fr)`, height: "1.6rem" }}>
        {span ? (
          <div
            title={`${String(entry.start)} → ${String(entry.end)}${entry.assignee ? ` · ${entry.assignee}` : ""}`}
            style={{ gridColumn: `${String(span.from)} / ${String(span.to)}`, background: "var(--accent, #5b8def)", borderRadius: "4px", color: "white", fontSize: "0.75rem", padding: "0.2rem 0.4rem", overflow: "hidden", whiteSpace: "nowrap" }}
          >
            {entry.assignee ?? entry.issueKey}
          </div>
        ) : (
          <span className="muted small" style={{ gridColumn: `1 / ${String(days + 1)}` }}>
            Set start and end dates
          </span>
        )}
      </div>
    </>
  );
}
