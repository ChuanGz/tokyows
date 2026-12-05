import { describe, expect, it } from "vitest";
import type { StageDefinition } from "../../../engine-client/types";
import { addStage, moveStage, removeStage } from "../state/flowDraft";

const stage = (key: string, number: number, reworkTargets: string[] = []): StageDefinition => ({
  number,
  key,
  name: key,
  label: `${String(number)} · ${key}`,
  ownerRole: "analyst",
  assignments: {},
  outputKind: "Analysis",
  goal: "",
  purpose: "",
  expectedOutput: "",
  needsWorkspace: false,
  gateAfter: null,
  reworkTargets,
});

const flow = [stage("analyze", 1), stage("design", 2, ["analyze"]), stage("verify", 3, ["analyze", "design"])];

describe("flow draft", () => {
  it("renumbers after a move and drops rework targets that now point forward", () => {
    const moved = moveStage(flow, 0, 1);
    expect(moved.map((s) => `${String(s.number)}:${s.key}`)).toEqual(["1:design", "2:analyze", "3:verify"]);
    expect(moved[0]?.reworkTargets).toEqual([]);
    expect(moved[2]?.reworkTargets).toEqual(["analyze", "design"]);
  });

  it("removes a stage and the rework targets that named it", () => {
    const removed = removeStage(flow, "design");
    expect(removed.map((s) => s.number)).toEqual([1, 2]);
    expect(removed[1]?.reworkTargets).toEqual(["analyze"]);
  });

  it("adds a stage with a unique key at the end", () => {
    const added = addStage(flow, "reviewer");
    expect(added[3]).toMatchObject({ number: 4, key: "stage-4", ownerRole: "reviewer", label: "4 · Stage 4" });
  });
});
