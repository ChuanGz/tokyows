import { useState } from "react";
import "../run.css";
import { engine } from "../../../engine-client/client";
import { runStateLabel, runStateTone } from "../../../engine-client/labels";
import type { RunDetail, RunRecord } from "../../../engine-client/types";
import { usePolling } from "../../../engine-client/usePolling";
import { Empty, Notice, Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";
import { LessonList } from "../../../ui/LessonList";
import { ActionPanel } from "../components/ActionPanel";
import { AttemptList } from "../components/AttemptList";
import { EvidenceList } from "../components/EvidenceList";
import { ExchangeList } from "../components/ExchangeList";
import { GuidanceList } from "../components/GuidanceList";
import { ReportsPanel } from "../components/ReportsPanel";
import { PermissionsPanel } from "../components/PermissionsPanel";
import { StandInList } from "../components/StandInList";
import { StageProgress } from "../components/StageProgress";
import { TimelineView } from "../components/TimelineView";
import { UsagePanel } from "../components/UsagePanel";

type WorkspaceTarget = "vscode" | "explorer";

const tabs = ["Timeline", "Reports (A/D)", "Work", "Handoffs", "Team Lead", "Lessons", "Permissions", "Operator stand-in", "Evidence", "Usage"] as const;
type TabName = (typeof tabs)[number];

export function RunPage({ runId }: { runId: string }) {
  const detail = usePolling(() => engine.run(runId), runId);
  const flow = usePolling(engine.flow, "", 60000);
  const [tab, setTab] = useState<TabName>("Timeline");
  const [openMessage, setOpenMessage] = useState<string | null>(null);
  const data = detail.data;

  async function handleOpenWorkspace(target: WorkspaceTarget) {
    setOpenMessage(null);
    try {
      const result = await engine.openWorkspace(runId, target);
      setOpenMessage(result.launched ? `Opened workspace in ${target}.` : (result.error ?? "Could not open workspace."));
    } catch (error) {
      setOpenMessage(error instanceof Error ? error.message : "Could not open workspace.");
    }
  }

  if (detail.error && !data) {
    return <Notice tone="critical">The run could not be loaded: {detail.error}</Notice>;
  }
  if (!data) {
    return <p className="muted">Loading run…</p>;
  }

  const run = data.run;
  return (
    <>
      <a className="small" href="#/runs">
        ← Runs
      </a>
      <RunHeader run={run} onOpen={(target) => { void handleOpenWorkspace(target); }} />
      {openMessage && <Notice tone="neutral">{openMessage}</Notice>}

      {flow.data && <StageProgress stages={flow.data.active.stages} run={run} attempts={data.attempts} />}
      {run.stateReason && <p className="small muted">{run.stateReason}</p>}

      <ActionPanel detail={data} stages={flow.data?.active.stages ?? []} onChanged={detail.refresh} />

      <div className="tabs" role="tablist">
        {tabs.map((name) => (
          <button key={name} role="tab" aria-selected={tab === name} onClick={() => { setTab(name); }}>
            {name}
            {name === "Team Lead" && data.guidance.length > 0 ? ` (${String(data.guidance.length)})` : ""}
            {name === "Lessons" && data.lessons.length > 0 ? ` (${String(data.lessons.length)})` : ""}
          </button>
        ))}
      </div>

      <RunTab tab={tab} runId={runId} detail={data} onChanged={detail.refresh} />
    </>
  );
}

function RunHeader({ run, onOpen }: { run: RunRecord; onOpen: (target: WorkspaceTarget) => void }) {
  return (
    <header className="page-header" style={{ marginTop: "0.5rem" }}>
      <div>
        <h1>{run.workLabel}</h1>
        <p>
          Started by {run.startedBy} {timeAgo(run.createdAt)} · repository {run.repositoryKey} · flow {run.flowVersion} · team {run.teamVersion}
          {run.workItem.url && (
            <>
              {" · "}
              <a href={run.workItem.url} target="_blank" rel="noreferrer">
                work item
              </a>
            </>
          )}
        </p>
      </div>
      <div className="row" style={{ alignItems: "center" }}>
        {run.workspacePath && (
          <>
            <button type="button" onClick={() => { onOpen("vscode"); }}>
              Open in VS Code
            </button>
            <button type="button" onClick={() => { onOpen("explorer"); }}>
              Open folder
            </button>
          </>
        )}
        <Tag tone={runStateTone[run.state]}>{runStateLabel[run.state]}</Tag>
      </div>
    </header>
  );
}

const runPanels = {
  Timeline: TimelineView,
  "Reports (A/D)": ReportsPanel,
  "Operator stand-in": StandInList,
  Evidence: EvidenceList,
  Usage: UsagePanel,
} as const;

function RunTab({ tab, runId, detail, onChanged }: { tab: TabName; runId: string; detail: RunDetail; onChanged: () => void }) {
  if (tab in runPanels) {
    const Panel = runPanels[tab as keyof typeof runPanels];
    return <Panel runId={runId} />;
  }
  switch (tab) {
    case "Work":
      return <AttemptList attempts={detail.attempts} findings={detail.findings} />;
    case "Handoffs":
      return <ExchangeList handoffs={detail.handoffs} questions={detail.questions} />;
    case "Team Lead":
      return <GuidanceList guidance={detail.guidance} runId={runId} revision={detail.run.revision} onChanged={onChanged} />;
    case "Lessons":
      return <RunLessons lessons={detail.lessons} />;
    case "Permissions":
      return <PermissionsPanel runId={runId} onChanged={onChanged} />;
    default:
      return null;
  }
}

function RunLessons({ lessons }: { lessons: RunDetail["lessons"] }) {
  if (lessons.length === 0) {
    return <Empty>This run has not taught the team a lesson yet. Decisions, rejected gates with a note, and corrected advice become lessons.</Empty>;
  }
  return <LessonList lessons={lessons} showRun={false} />;
}
