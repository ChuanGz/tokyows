import type { AlertKind, AttemptState, RunState, UrgentKind } from "./types";

type Tone = "neutral" | "info" | "good" | "warning" | "serious" | "critical";

export const runStateTone: Record<RunState, Tone> = {
  Queued: "neutral",
  Running: "info",
  AwaitingApproval: "warning",
  AwaitingDecision: "warning",
  AwaitingCompletionConfirmation: "warning",
  Blocked: "critical",
  Failed: "critical",
  Cancelled: "neutral",
  Done: "good",
};

export const runStateLabel: Record<RunState, string> = {
  Queued: "Queued",
  Running: "Running",
  AwaitingApproval: "Waiting for your approval",
  AwaitingDecision: "Waiting for your decision",
  AwaitingCompletionConfirmation: "Ready for completion",
  Blocked: "Blocked",
  Failed: "Failed",
  Cancelled: "Cancelled",
  Done: "Done",
};

export const attemptStateTone: Record<AttemptState, Tone> = {
  Queued: "neutral",
  Running: "info",
  Completed: "good",
  Failed: "serious",
  NeedsDecision: "warning",
  Errored: "critical",
  Discarded: "neutral",
};

export const attemptStateLabel: Record<AttemptState, string> = {
  Queued: "Queued",
  Running: "Working",
  Completed: "Completed",
  Failed: "Goal not reached",
  NeedsDecision: "Needs a decision",
  Errored: "Could not run",
  Discarded: "Not used",
};

export const alertKindLabel: Record<AlertKind, string> = {
  Conflict: "Conflict between Agents",
  UpstreamRework: "Repeated upstream rework",
  Blocker: "Blocked work",
  Execution: "Execution failure",
};

export const urgentKindLabel: Record<UrgentKind, string> = {
  Alert: "Alert",
  Decision: "Decision",
  Approval: "Approval",
  Completion: "Confirm completion",
  Blocked: "Blocked",
};

export const urgentKindTone: Record<UrgentKind, Tone> = {
  Alert: "serious",
  Decision: "warning",
  Approval: "warning",
  Completion: "good",
  Blocked: "critical",
};
