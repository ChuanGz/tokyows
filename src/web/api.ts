export interface ProjectSummary {
  key: string;
  name: string;
  root: string;
  demo: boolean;
}

export interface Flags {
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
  project: ProjectSummary | null;
}

export type EngineFlag = Exclude<keyof Flags, "project">;

export const engineFlags: EngineFlag[] = ["home", "runs", "flow", "knowledge", "team", "skills", "work", "connect", "growth", "pool", "office", "settings"];

export class FeatureDisabledError extends Error {}

export function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isProject(value: unknown): value is Omit<ProjectSummary, "demo"> & { demo?: unknown } {
  return isObject(value) && typeof value.key === "string" && typeof value.name === "string" && typeof value.root === "string";
}

export async function loadFlags(signal: AbortSignal): Promise<Flags> {
  const response = await fetch("/api/features", { signal });
  if (!response.ok) throw new Error("Request failed.");
  const flags: unknown = await response.json();
  if (!isObject(flags)) throw new Error("Invalid availability response.");
  const enabled = Object.fromEntries(engineFlags.map((flag) => [flag, flags[flag] === true])) as Record<EngineFlag, boolean>;
  const project = isProject(flags.project) ? { ...flags.project, demo: flags.project.demo === true } : null;
  return { ...enabled, project };
}
