import { describe, expect, it } from "vitest";
import type { Proposal } from "../../../engine-client/types";
import { adoptionLabel, nextActions, scoreRows, signalEvidence } from "../state/proposalDraft";

const proposal = (change: Partial<Proposal>): Proposal => ({
  id: "grw_1",
  targetKind: "skill",
  targetId: "analyze",
  baseVersion: 1,
  title: "Ask for rounding first",
  evidence: "",
  signalKey: null,
  change: { instructions: "x" },
  rubric: ["Addresses the cause", "Stays in role"],
  status: "Evaluated",
  evaluation: null,
  approvedBy: null,
  approvedAt: null,
  predecessorVersion: null,
  activatedVersion: null,
  activatedAt: null,
  rolledBackAt: null,
  note: null,
  revision: 1,
  createdBy: "the operator",
  createdAt: "",
  adoption: null,
  ...change,
});

describe("growth proposals", () => {
  it("never offers activation before approval, or approval before evaluation", () => {
    expect(nextActions("Draft")).toEqual(["evaluate", "reject"]);
    expect(nextActions("Evaluated")).toEqual(["approve", "reject"]);
    expect(nextActions("Approved")).toEqual(["activate", "reject"]);
    expect(nextActions("Active")).toEqual(["rollback"]);
    expect(nextActions("RolledBack")).toEqual([]);
  });

  it("shows the score change per rubric item", () => {
    const evaluated = proposal({
      evaluation: { result: { verdict: "better", beforeScores: [2, 4], afterScores: [4, 3], rationale: "", risks: [] }, error: null, inputTokens: 10, outputTokens: 5, evaluatedAt: "" },
    });
    expect(scoreRows(evaluated)).toEqual([
      { item: "Addresses the cause", before: 2, after: 4, delta: "+2" },
      { item: "Stays in role", before: 4, after: 3, delta: "-1" },
    ]);
  });

  it("drafts evidence from a signal and labels adoption", () => {
    expect(
      signalEvidence({ key: "k", kind: "recurring-failure", subject: "Aoi failed analyze in 2 runs", count: 2, runIds: ["r1", "r2"], examples: ["Missed rounding."], suggestedTargetKind: "agent", suggestedTargetId: "aoi" }),
    ).toBe("Aoi failed analyze in 2 runs (2 events in runs r1, r2).\n- Missed rounding.");
    expect(adoptionLabel(proposal({ adoption: { countBefore: 3, countSince: 1, runsSince: 4 } }))).toEqual({ text: "1 since adoption (4 runs) vs 3 before", tone: "good" });
  });
});
