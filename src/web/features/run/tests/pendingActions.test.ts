import { describe, expect, it } from "vitest";
import type { RunDetail, RunState } from "../../../engine-client/types";
import { canCancel, pendingActions } from "../state/pendingActions";

function detail(state: RunState, overrides: Partial<RunDetail> = {}): RunDetail {
  return {
    run: { id: "run_1", state, revision: 3 } as RunDetail["run"],
    attempts: [],
    gates: [],
    decisions: [],
    alerts: [],
    guidance: [],
    handoffs: [],
    questions: [],
    findings: [],
    notifications: [],
    lessons: [],
    ...overrides,
  };
}

describe("pendingActions", () => {
  it("lists decisions before gates and alerts", () => {
    const actions = pendingActions(
      detail("AwaitingDecision", {
        decisions: [{ id: "d1", status: "Pending" } as RunDetail["decisions"][number], { id: "d0", status: "Decided" } as RunDetail["decisions"][number]],
        gates: [{ id: "g1", status: "Open" } as RunDetail["gates"][number]],
        alerts: [{ id: "a1", status: "Open" } as RunDetail["alerts"][number]],
      }),
    );

    expect(actions.map((action) => action.kind)).toEqual(["decision", "gate", "alert"]);
  });

  it("offers resume only for a blocked run", () => {
    expect(pendingActions(detail("Blocked")).map((action) => action.kind)).toEqual(["resume"]);
    expect(pendingActions(detail("Running"))).toEqual([]);
  });

  it("offers nothing on a finished run", () => {
    const done = detail("Done", { alerts: [{ id: "a1", status: "Open" } as RunDetail["alerts"][number]] });
    expect(pendingActions(done)).toEqual([]);
    expect(canCancel(done)).toBe(false);
  });
});
