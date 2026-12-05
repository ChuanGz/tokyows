export interface Milestone {
  title: string;
  complete: boolean;
}

export interface Goal {
  id: string;
  title: string;
  summary: string;
  milestones: Milestone[];
}

export interface Report {
  passed: boolean;
  steps: {
    key: string;
    label: string;
    result: { passed: boolean; detail: string };
  }[];
}

export class FeatureDisabledError extends Error {}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isMilestone(value: unknown): value is Milestone {
  return isObject(value) && typeof value.title === "string" && typeof value.complete === "boolean";
}

function isGoal(value: unknown): value is Goal {
  return (
    isObject(value) && typeof value.id === "string" && typeof value.title === "string" &&
    typeof value.summary === "string" && Array.isArray(value.milestones) &&
    value.milestones.every(isMilestone)
  );
}

function isStep(value: unknown): value is Report["steps"][number] {
  return (
    isObject(value) && typeof value.key === "string" && typeof value.label === "string" &&
    isObject(value.result) && typeof value.result.passed === "boolean" &&
    typeof value.result.detail === "string"
  );
}

async function request(url: string, options: RequestInit): Promise<unknown> {
  const response = await fetch(url, options);
  if (response.ok) {
    return response.json();
  }
  if (response.status === 404 && response.headers.get("Content-Type")?.includes("problem+json")) {
    const detail: unknown = await response.json();
    if (isObject(detail) && detail.type === "urn:tokyows:feature-disabled") {
      throw new FeatureDisabledError();
    }
  }
  throw new Error("Request failed.");
}

export async function loadGoals(signal: AbortSignal): Promise<Goal[]> {
  const flags = await request("/api/features", { signal });
  if (!isObject(flags) || typeof flags.goalWorkflow !== "boolean") {
    throw new Error("Invalid availability response.");
  }
  if (!flags.goalWorkflow) {
    throw new FeatureDisabledError();
  }
  const goals = await request("/api/goals", { signal });
  if (!Array.isArray(goals) || !goals.every(isGoal)) {
    throw new Error("Invalid goal list.");
  }
  return goals;
}

export async function runGoal(id: string, signal: AbortSignal): Promise<Report> {
  const result = await request("/api/goals/" + encodeURIComponent(id) + "/run", {
    method: "POST",
    signal,
  });
  if (!isObject(result) || typeof result.passed !== "boolean" ||
      !Array.isArray(result.steps) || !result.steps.every(isStep)) {
    throw new Error("Invalid workflow report.");
  }
  return { passed: result.passed, steps: result.steps };
}
