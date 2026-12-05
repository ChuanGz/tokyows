import { describe, expect, it } from "vitest";
import type { AgentActivity, FeedSnapshot } from "../../feed/engineFeed";
import { toVisuals } from "../visualState";

const now = new Date("2026-12-02T12:00:00Z");

function snapshot(activity: Partial<AgentActivity> | null, runState = "Running", events: FeedSnapshot["events"] = []): FeedSnapshot {
  return {
    agents: [
      { id: "kai", name: "Kai", roleKey: "backend-engineer", roleTitle: ".NET", label: "Kai · .NET" },
      { id: "team-lead", name: "", roleKey: "team-lead", roleTitle: "Team Lead", label: "Team Lead" },
    ],
    activity: activity
      ? [{ agentLabel: "Kai · .NET", roleKey: "backend-engineer", runId: "run_1", stageName: "Implement", area: "backend", state: "Running", summary: null, updatedAt: "2026-12-02T11:59:00Z", ...activity }]
      : [],
    runs: [{ runId: "run_1", workLabel: "GOAL-1", state: runState, stageKey: "implement" }],
    events,
    receivedAt: now,
  };
}

function visualAt(s: FeedSnapshot, index: number) {
  const visual = toVisuals(s, now)[index];
  if (!visual) throw new Error("Expected a visual for every agent.");
  return visual;
}

const kai = (s: FeedSnapshot) => visualAt(s, 0);
const lead = (s: FeedSnapshot) => visualAt(s, 1);

describe("toVisuals", () => {
  it("shows a running attempt as working with its stage and area", () => {
    expect(kai(snapshot({ state: "Running" }))).toMatchObject({ visual: "working", caption: "Implement (backend)" });
  });

  it("shows a fresh completion as a handoff, an old one as idle", () => {
    expect(kai(snapshot({ state: "Completed", updatedAt: "2026-12-02T11:59:50Z" })).visual).toBe("handing-off");
    expect(kai(snapshot({ state: "Completed", updatedAt: "2026-12-02T11:50:00Z" })).visual).toBe("idle");
  });

  it("shows failures, decisions, and blocked runs distinctly", () => {
    expect(kai(snapshot({ state: "Failed" })).visual).toBe("struggling");
    expect(kai(snapshot({ state: "NeedsDecision" })).visual).toBe("waiting");
    expect(kai(snapshot({ state: "Running" }, "Blocked")).visual).toBe("blocked");
  });

  it("shows an Agent with no work as idle", () => {
    expect(kai(snapshot(null)).visual).toBe("idle");
  });

  it("shows the Team Lead advising while a request is unanswered", () => {
    const requested = { seq: 1, runId: "run_1", at: "2026-12-02T11:58:00Z", type: "escalations.requested", actor: "Kai", summary: "", details: { guidanceId: "g1" } };
    const answered = { ...requested, seq: 2, type: "escalations.answered", at: "2026-12-02T11:59:00Z" };
    expect(lead(snapshot(null, "Running", [requested])).visual).toBe("advising");
    expect(lead(snapshot(null, "Running", [requested, answered])).visual).toBe("idle");
  });
});
