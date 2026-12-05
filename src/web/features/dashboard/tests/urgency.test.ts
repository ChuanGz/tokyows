import { describe, expect, it } from "vitest";
import type { UrgentItem, UrgentKind } from "../../../engine-client/types";
import { urgentHeadline } from "../state/urgency";

const item = (kind: UrgentKind): UrgentItem => ({
  kind,
  alertKind: null,
  runId: "run_1",
  workLabel: "GOAL-1: Show the next milestone",
  title: "t",
  detail: "d",
  targetId: null,
  revision: 1,
  since: "2026-12-02T10:00:00Z",
});

describe("urgentHeadline", () => {
  it("says when nothing needs the operator", () => {
    expect(urgentHeadline([])).toBe("Nothing needs you right now.");
  });

  it("counts items by kind, most urgent first", () => {
    expect(urgentHeadline([item("Decision"), item("Alert"), item("Decision")])).toBe("3 items need you: 1 alert, 2 decisions.");
    expect(urgentHeadline([item("Completion")])).toBe("1 item needs you: 1 completion to confirm.");
  });
});
