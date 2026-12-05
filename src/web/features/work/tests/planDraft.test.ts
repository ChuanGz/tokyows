import { describe, expect, it } from "vitest";
import type { DropPlanEntry, RefinementRecord, Sprint } from "../../../engine-client/types";
import { barSpan, nextToStart, planProblems, removeEntry, sprintDays, startOrder, upsertEntry } from "../state/planDraft";

const sprint: Sprint = { source: "jira", id: "1", name: "Sprint 1", state: "active", start: "2026-12-01T00:00:00Z", end: "2026-12-14T00:00:00Z" };
const entry = (issueKey: string, start: string | null, end: string | null, dependsOn: string[] = []): DropPlanEntry => ({ issueKey, assignee: null, start, end, dependsOn, note: null });
const refined = (issueKey: string, verdict: "ready" | "needs-work"): RefinementRecord =>
  ({ id: issueKey, source: "jira", issueKey, model: "m", effort: "e", state: "Completed", verdict, report: null, research: null, error: null, durationMs: 1, createdAt: "" });

describe("drop plan draft", () => {
  it("lays out sprint days and clips bars to the sprint", () => {
    const days = sprintDays(sprint);
    expect(days).toHaveLength(14);
    expect(barSpan(entry("A", "2026-12-03", "2026-12-05"), days)).toEqual({ from: 3, to: 6 });
    expect(barSpan(entry("A", "2026-11-20", "2026-12-20"), days)).toEqual({ from: 1, to: 15 });
    expect(barSpan(entry("A", null, "2026-12-05"), days)).toBeNull();
  });

  it("orders by dependency then start date, and detects cycles", () => {
    expect(startOrder([entry("B", "2026-12-06", null, ["A"]), entry("A", "2026-12-02", null), entry("C", "2026-12-01", null)])).toEqual(["C", "A", "B"]);
    expect(startOrder([entry("A", null, null, ["B"]), entry("B", null, null, ["A"])])).toBeNull();
  });

  it("names problems the engine would reject", () => {
    expect(planProblems([entry("A", "2026-12-05", "2026-12-03", ["Z"]), entry("X", null, null)], ["A"])).toEqual([
      "A ends before it starts.",
      "A depends on Z, which is not planned.",
      "X has left the sprint.",
    ]);
  });

  it("adds, edits, and removes entries with their dependencies", () => {
    const plan = upsertEntry(upsertEntry([], "A", { start: "2026-12-01" }), "B", { dependsOn: ["A"] });
    expect(upsertEntry(plan, "A", { end: "2026-12-02" })[0]).toMatchObject({ start: "2026-12-01", end: "2026-12-02" });
    expect(removeEntry(plan, "A")).toEqual([entry("B", null, null)]);
  });

  it("starts the first ready ticket in order that has not started", () => {
    expect(nextToStart(["A", "B", "C"], [refined("A", "ready"), refined("B", "needs-work"), refined("C", "ready")], new Set(["A"]))).toBe("C");
  });
});
