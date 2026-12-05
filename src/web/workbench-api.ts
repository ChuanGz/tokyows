import { isObject, isRunState, readJson } from "./api";
import type { RunState } from "./api";

interface RecentRun {
  id: string;
  title: string;
  project: string;
  updatedAt: string;
  state: RunState;
}

export interface HomeSummary {
  total: number;
  waiting: number;
  completed: number;
  needsAttention: number;
  recent: RecentRun[];
}

function isRecentRun(value: unknown): value is RecentRun {
  return isObject(value) && typeof value.id === "string" && typeof value.title === "string" &&
    typeof value.project === "string" && typeof value.updatedAt === "string" && isRunState(value.state);
}

function isHome(value: unknown): value is HomeSummary {
  return isObject(value) && typeof value.total === "number" && typeof value.waiting === "number" &&
    typeof value.completed === "number" && typeof value.needsAttention === "number" &&
    Array.isArray(value.recent) && value.recent.every(isRecentRun);
}

export function loadHome(signal: AbortSignal): Promise<HomeSummary> {
  return readJson("/api/home", { signal }, isHome);
}

export function jsonRequest(method: string, body: object, signal: AbortSignal): RequestInit {
  return { method, signal, headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) };
}

interface FlowStage {
  key: string;
  label: string;
  approvalAfter: boolean;
}

export interface FlowView {
  revision: number;
  feedback: boolean;
  steps: FlowStage[];
}

function isFlowStage(value: unknown): value is FlowStage {
  return isObject(value) && typeof value.key === "string" && typeof value.label === "string" &&
    typeof value.approvalAfter === "boolean";
}

function isFlow(value: unknown): value is FlowView {
  return isObject(value) && typeof value.revision === "number" && typeof value.feedback === "boolean" &&
    Array.isArray(value.steps) && value.steps.every(isFlowStage);
}

export function loadFlow(signal: AbortSignal): Promise<FlowView> {
  return readJson("/api/flow", { signal }, isFlow);
}

export function saveFlow(revision: number, feedback: boolean, signal: AbortSignal): Promise<FlowView> {
  return readJson("/api/flow", jsonRequest("PUT", { revision, feedback }, signal), isFlow);
}
