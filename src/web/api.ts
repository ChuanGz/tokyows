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

export class FeatureDisabledError extends Error {}

const runStates = new Set<string>(["awaitingApproval", "passed", "stopped", "rejected"]);

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isSample(value: unknown): value is Sample {
  return isObject(value) &&
    typeof value.id === "string" && typeof value.project === "string" &&
    typeof value.title === "string" && typeof value.request === "string";
}

function isRunState(value: unknown): value is RunState {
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

async function readRun(url: string, options: RequestInit): Promise<WorkflowRun> {
  const data = await request(url, options);
  if (!isObject(data) || typeof data.id !== "string" || !isReport(data.report)) {
    throw new Error("Invalid workflow run.");
  }
  return { id: data.id, report: data.report };
}

export async function loadSamples(signal: AbortSignal): Promise<Sample[]> {
  const flags = await request("/api/features", { signal });
  if (!isObject(flags) || typeof flags.workflowPlayground !== "boolean") {
    throw new Error("Invalid availability response.");
  }
  if (!flags.workflowPlayground) {
    throw new FeatureDisabledError();
  }
  const samples = await request("/api/playground/samples", { signal });
  if (!Array.isArray(samples) || !samples.every(isSample)) {
    throw new Error("Invalid work item list.");
  }
  return samples;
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
