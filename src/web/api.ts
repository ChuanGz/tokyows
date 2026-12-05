export interface Sample {
  id: string;
  project: string;
  title: string;
  request: string;
}

export type RunState = "awaitingApproval" | "passed" | "stopped" | "rejected";

export interface Report {
  state: RunState;
  gate: string | null;
  steps: {
    key: string;
    label: string;
    result: { passed: boolean; detail: string };
  }[];
}

export interface WorkflowRun {
  id: string;
  report: Report;
}

export interface Flags {
  workflowPlayground: boolean;
  runHistory: boolean;
  home: boolean;
  flow: boolean;
  growth: boolean;
  office: boolean;
  pool: boolean;
  team: boolean;
  runs: boolean;
  knowledge: boolean;
  skills: boolean;
  work: boolean;
  connect: boolean;
  settings: boolean;
}

const optionalFlags = ["runHistory", "home", "flow", "growth", "office", "pool", "team", "runs", "knowledge", "skills", "work", "connect", "settings"] as const;

export interface RunEvent {
  sequence: number;
  label: string;
  detail: string;
  attemptId: string | null;
}

export interface HistoryRun extends WorkflowRun {
  project: string;
  title: string;
  timeline: RunEvent[];
}

export class FeatureDisabledError extends Error {}

const runStates = new Set<string>(["awaitingApproval", "passed", "stopped", "rejected"]);

export function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isSample(value: unknown): value is Sample {
  return isObject(value) &&
    typeof value.id === "string" && typeof value.project === "string" &&
    typeof value.title === "string" && typeof value.request === "string";
}

export function isRunState(value: unknown): value is RunState {
  return typeof value === "string" && runStates.has(value);
}

function isStep(value: unknown): value is Report["steps"][number] {
  return isObject(value) && typeof value.key === "string" && typeof value.label === "string" &&
    isObject(value.result) && typeof value.result.passed === "boolean" &&
    typeof value.result.detail === "string";
}

function isReport(value: unknown): value is Report {
  if (!isObject(value) || !isRunState(value.state) || !Array.isArray(value.steps) || !value.steps.every(isStep)) {
    return false;
  }
  return value.state === "awaitingApproval" ? typeof value.gate === "string" : value.gate === null;
}

async function request(url: string, options: RequestInit): Promise<unknown> {
  const response = await fetch(url, options);
  if (response.ok) {
    return response.json();
  }
  if (response.status === 404 && response.headers.get("Content-Type")?.includes("problem+json")) {
    const problem: unknown = await response.json();
    if (isObject(problem) && problem.type === "urn:tokyows:feature-disabled") {
      throw new FeatureDisabledError();
    }
  }
  throw new Error("Request failed.");
}

export async function readJson<T>(url: string, options: RequestInit, check: (value: unknown) => value is T): Promise<T> {
  const value = await request(url, options);
  if (!check(value)) throw new Error("Invalid response.");
  return value;
}

async function readRun(url: string, options: RequestInit): Promise<WorkflowRun> {
  const data = await request(url, options);
  if (!isObject(data) || typeof data.id !== "string" || !isReport(data.report)) {
    throw new Error("Invalid workflow run.");
  }
  return { id: data.id, report: data.report };
}

export async function loadFlags(signal: AbortSignal): Promise<Flags> {
  const flags = await request("/api/features", { signal });
  if (!isObject(flags) || typeof flags.workflowPlayground !== "boolean") {
    throw new Error("Invalid availability response.");
  }
  const enabled = Object.fromEntries(optionalFlags.map((flag) => [flag, flags[flag] === true])) as Record<(typeof optionalFlags)[number], boolean>;
  return { workflowPlayground: flags.workflowPlayground, ...enabled };
}

export async function loadSamples(signal: AbortSignal): Promise<Sample[]> {
  const samples = await request("/api/playground/samples", { signal });
  if (!Array.isArray(samples) || !samples.every(isSample)) {
    throw new Error("Invalid work item list.");
  }
  return samples;
}

function isRunEvent(value: unknown): value is RunEvent {
  return isObject(value) && typeof value.sequence === "number" &&
    typeof value.label === "string" && typeof value.detail === "string" &&
    (value.attemptId === null || typeof value.attemptId === "string");
}

function isHistoryRun(value: unknown): value is HistoryRun {
  return isObject(value) && typeof value.id === "string" &&
    typeof value.project === "string" && typeof value.title === "string" &&
    isReport(value.report) && Array.isArray(value.timeline) && value.timeline.every(isRunEvent);
}

export async function loadHistory(signal: AbortSignal): Promise<HistoryRun[]> {
  const history = await request("/api/history/runs", { signal });
  if (!Array.isArray(history) || !history.every(isHistoryRun)) {
    throw new Error("Invalid run history.");
  }
  return history;
}

export function startRun(id: string, signal: AbortSignal): Promise<WorkflowRun> {
  return readRun("/api/playground/samples/" + encodeURIComponent(id) + "/runs", {
    method: "POST",
    signal,
  });
}

export function decideRun(id: string, gate: string, approved: boolean, signal: AbortSignal): Promise<WorkflowRun> {
  return readRun("/api/playground/runs/" + encodeURIComponent(id) + "/decision", {
    method: "POST",
    signal,
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ gate, approved }),
  });
}
