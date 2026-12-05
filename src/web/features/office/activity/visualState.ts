import type { Agent, AgentActivity, FeedSnapshot } from "../feed/engineFeed";

export type Visual = "idle" | "working" | "waiting" | "struggling" | "blocked" | "handing-off" | "advising";

export interface AgentVisual {
  label: string;
  roleKey: string;
  visual: Visual;
  caption: string;
}

const handoffMs = 20_000;

export const visualText: Record<Visual, string> = {
  idle: "Idle",
  working: "Working",
  waiting: "Waiting for the operator",
  struggling: "Retrying",
  blocked: "Blocked",
  "handing-off": "Handing off",
  advising: "Advising",
};

const activityVisual: Partial<Record<AgentActivity["state"], Visual>> = {
  Running: "working",
  Queued: "working",
  NeedsDecision: "waiting",
  Failed: "struggling",
  Errored: "blocked",
};

function visualFor(activity: AgentActivity, run: string | undefined, now: Date): Visual {
  if (run === "Blocked") return activity.state === "Completed" ? "idle" : "blocked";
  const mapped = activityVisual[activity.state];
  if (mapped) return mapped;
  const fresh = now.getTime() - new Date(activity.updatedAt).getTime() < handoffMs;
  return activity.state === "Completed" && fresh ? "handing-off" : "idle";
}

function teamLeadVisual(agent: Agent, snapshot: FeedSnapshot): AgentVisual {
  const advising = teamLeadAdvising(snapshot);
  return { label: agent.label, roleKey: agent.roleKey, visual: advising ? "advising" : "idle", caption: advising ? "Answering a request" : "" };
}

function agentVisual(agent: Agent, snapshot: FeedSnapshot, runState: Map<string, string>, now: Date): AgentVisual {
  if (agent.roleKey === "team-lead") return teamLeadVisual(agent, snapshot);
  const activity = snapshot.activity.find((item) => item.roleKey === agent.roleKey);
  if (!activity) return { label: agent.label, roleKey: agent.roleKey, visual: "idle", caption: "" };
  const caption = `${activity.stageName}${activity.area ? ` (${activity.area})` : ""}`;
  const run = runState.get(activity.runId);
  const visual = visualFor(activity, run, now);
  return { label: agent.label, roleKey: agent.roleKey, visual, caption: visual === "idle" && !run ? "" : caption };
}

export function toVisuals(snapshot: FeedSnapshot, now: Date = snapshot.receivedAt): AgentVisual[] {
  const runState = new Map(snapshot.runs.map((run) => [run.runId, run.state]));
  return snapshot.agents.map((agent) => agentVisual(agent, snapshot, runState, now));
}

function guidanceId(details: Record<string, unknown>): string {
  const value = details["guidanceId"];
  return typeof value === "string" || typeof value === "number" ? String(value) : "";
}

function teamLeadAdvising(snapshot: FeedSnapshot): boolean {
  const open = new Set<string>();
  for (const event of snapshot.events) {
    const id = guidanceId(event.details);
    if (event.type === "escalations.requested") open.add(id);
    if (event.type === "escalations.answered") open.delete(id);
  }
  return open.size > 0;
}
