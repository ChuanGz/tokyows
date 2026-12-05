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
