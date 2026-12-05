import type { GrowthSignal, Proposal, ProposalStatus } from "../../../engine-client/types";

export type ProposalAction = "evaluate" | "approve" | "reject" | "activate" | "rollback";

export function nextActions(status: ProposalStatus): ProposalAction[] {
  switch (status) {
    case "Draft":
    case "EvaluationFailed":
      return ["evaluate", "reject"];
    case "Evaluated":
      return ["approve", "reject"];
    case "Approved":
      return ["activate", "reject"];
    case "Active":
      return ["rollback"];
    default:
      return [];
  }
}

export const actionLabels: Record<ProposalAction, string> = {
  evaluate: "Run before/after evaluation",
  approve: "Approve",
  reject: "Reject",
  activate: "Activate as new version",
  rollback: "Roll back",
};

export function scoreRows(proposal: Proposal): { item: string; before: number; after: number; delta: string }[] {
  const result = proposal.evaluation?.result;
  if (!result) return [];
  return proposal.rubric.map((item, index) => {
    const before = result.beforeScores[index] ?? 0;
    const after = result.afterScores[index] ?? 0;
    const change = after - before;
    return { item, before, after, delta: change > 0 ? `+${String(change)}` : String(change) };
  });
}

export function signalEvidence(signal: GrowthSignal): string {
  return [`${signal.subject} (${String(signal.count)} events in runs ${signal.runIds.join(", ")}).`, ...signal.examples.map((example) => `- ${example}`)].join("\n");
}

export function adoptionLabel(proposal: Proposal): { text: string; tone: "good" | "warning" | "neutral" } | null {
  const adoption = proposal.adoption;
  if (!adoption) return null;
  const text = `${String(adoption.countSince)} since adoption (${String(adoption.runsSince)} runs) vs ${String(adoption.countBefore)} before`;
  if (adoption.countSince < adoption.countBefore) return { text, tone: "good" };
  if (adoption.countSince > adoption.countBefore) return { text, tone: "warning" };
  return { text, tone: "neutral" };
}

export function statusTone(status: ProposalStatus): "good" | "warning" | "critical" | "info" | "neutral" {
  switch (status) {
    case "Active":
      return "good";
    case "Approved":
    case "Evaluated":
      return "info";
    case "Evaluating":
    case "Draft":
      return "neutral";
    case "EvaluationFailed":
    case "RolledBack":
      return "warning";
    default:
      return "critical";
  }
}
