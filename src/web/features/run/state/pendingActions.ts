import type { AlertRecord, DecisionRecord, GateRecord, RunDetail } from "../../../engine-client/types";

export type PendingAction =
  | { kind: "gate"; gate: GateRecord }
  | { kind: "decision"; decision: DecisionRecord }
  | { kind: "alert"; alert: AlertRecord }
  | { kind: "resume" };

const finalStates = new Set(["Done", "Cancelled", "Failed"]);

export function pendingActions(detail: RunDetail): PendingAction[] {
  if (finalStates.has(detail.run.state)) {
    return [];
  }

  const actions: PendingAction[] = [];
  for (const decision of detail.decisions.filter((item) => item.status === "Pending")) {
    actions.push({ kind: "decision", decision });
  }
  for (const gate of detail.gates.filter((item) => item.status === "Open")) {
    actions.push({ kind: "gate", gate });
  }
  if (detail.run.state === "Blocked") {
    actions.push({ kind: "resume" });
  }
  for (const alert of detail.alerts.filter((item) => item.status === "Open")) {
    actions.push({ kind: "alert", alert });
  }
  return actions;
}

export function canCancel(detail: RunDetail): boolean {
  return !finalStates.has(detail.run.state);
}
