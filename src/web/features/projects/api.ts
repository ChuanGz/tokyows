import type { ProjectSummary } from "../../api";
import { writeHeaders } from "../../engine-client/writeHeaders";

export interface RegisteredProject {
  key: string;
  name: string;
  root: string;
  lastOpenedAt: string | null;
}

export interface ProjectList {
  current: ProjectSummary | null;
  projects: RegisteredProject[];
  defaultParent: string;
  changesPending: boolean;
}

export interface ProjectRepository {
  key: string;
  path: string;
  defaultBranch: string | null;
  direct: boolean;
}

export interface RepositoryStatus {
  path: string;
  exists: boolean;
  isGitRoot: boolean;
  branch: string | null;
  defaultBranch: string | null;
  remote: string | null;
  clean: boolean;
  problem: string | null;
}

export type WorkItemProvider = "local" | "jira" | "github";

export interface Integration {
  enabled: boolean;
  settings: Record<string, unknown>;
}

export interface TeamLeadDocument {
  name: string;
  content: string;
  updatedAt: string;
}

export interface ProjectSettings {
  project: ProjectSummary;
  repositories: ProjectRepository[];
  workItems: { mode: "offline" | "online"; provider: WorkItemProvider; directory: string; repository: string | null };
  integrations: Record<string, Integration>;
  teamLead: TeamLeadDocument[];
  changesPending: boolean;
}

export interface RepositoryAssignment {
  source: string;
  workKey: string;
  repositoryKey: string;
  origin: string;
  reason: string;
  updatedAt: string;
}

export interface GitHubCheckStep {
  name: string;
  status: "Passed" | "Failed" | "Skipped";
  message: string;
}

export interface GitHubConnectionReport {
  connected: boolean;
  tokenMethod: string;
  issuesFound: number | null;
  expectedIssues: number;
  steps: GitHubCheckStep[];
}

export interface GitHubSyncEntry {
  key: string;
  outcome: "Created" | "Linked" | "Failed";
  number: number | null;
  url: string | null;
  message: string;
}

export interface GitHubSyncReport {
  items: GitHubSyncEntry[];
  error: string | null;
  created: number;
  linked: number;
  failed: number;
}

export class ProjectError extends Error {}

async function send<T>(path: string, method: string, body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    headers: writeHeaders(),
    body: body === undefined ? null : JSON.stringify(body),
  });
  const text = await response.text();
  const data: unknown = text.length > 0 ? JSON.parse(text) : null;
  if (!response.ok) {
    const message = typeof data === "object" && data !== null && "message" in data && typeof data.message === "string" ? data.message : `${String(response.status)} ${response.statusText}`;
    throw new ProjectError(message);
  }
  return data as T;
}

export const projects = {
  list: () => send<ProjectList>("/api/projects", "GET"),
  create: (key: string, name: string, root: string) => send<unknown>("/api/projects", "POST", { key, name, root: root || null }),
  open: (key: string | null, root: string | null) => send<unknown>("/api/projects/open", "POST", { key, root }),
  forget: (key: string) => send<unknown>(`/api/projects/${encodeURIComponent(key)}`, "DELETE"),
  reload: (force = false) => send<unknown>(`/api/projects/reload${force ? "?force=true" : ""}`, "POST"),
  settings: () => send<ProjectSettings>("/api/project", "GET"),
  addRepository: (key: string, path: string, url: string, defaultBranch: string) =>
    send<unknown>("/api/project/repositories", "POST", { key, path: path || null, url: url || null, defaultBranch: defaultBranch || null }),
  updateRepository: (key: string, path: string, defaultBranch: string) =>
    send<unknown>(`/api/project/repositories/${encodeURIComponent(key)}`, "PUT", { key, path: path || null, url: null, defaultBranch: defaultBranch || null }),
  removeRepository: (key: string) => send<unknown>(`/api/project/repositories/${encodeURIComponent(key)}`, "DELETE"),
  repositoryStatus: (key: string) => send<RepositoryStatus>(`/api/project/repositories/${encodeURIComponent(key)}/status`, "GET"),
  saveWorkItems: (provider: WorkItemProvider, directory: string, repository: string) =>
    send<unknown>("/api/project/work-items", "PUT", { provider, directory: directory || null, repository: repository || null }),
  saveIntegration: (name: string, enabled: boolean, settings: Record<string, unknown>) =>
    send<unknown>(`/api/project/integrations/${encodeURIComponent(name)}`, "PUT", { enabled, settings }),
  saveTeamLead: (name: string, content: string) => send<unknown>(`/api/project/team-lead/${encodeURIComponent(name)}`, "PUT", { content }),
  assignments: () => send<RepositoryAssignment[]>("/api/project/assignments", "GET"),
  forgetAssignment: (source: string, key: string) => send<unknown>(`/api/project/assignments/${encodeURIComponent(source)}/${encodeURIComponent(key)}`, "DELETE"),
  checkGitHub: () => send<GitHubConnectionReport>("/api/project/github/check", "POST"),
  syncGitHub: () => send<GitHubSyncReport>("/api/project/github/sync", "POST"),
};

async function openProjectKey(): Promise<string | null | undefined> {
  try {
    const response = await fetch("/api/features");
    if (!response.ok) return undefined;
    const flags = (await response.json()) as { project: { key: string } | null };
    return flags.project?.key ?? null;
  } catch {
    return undefined;
  }
}

export async function waitForProject(key: string | null, attempts = 60): Promise<boolean> {
  for (let attempt = 0; attempt < attempts; attempt++) {
    await new Promise((resolve) => setTimeout(resolve, 1000));
    if ((await openProjectKey()) === key) return true;
  }
  return false;
}

export function message(reason: unknown): string {
  return reason instanceof Error ? reason.message : String(reason);
}
