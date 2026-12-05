import type { DropPlanEntry, RefinementRecord, Sprint } from "../../../engine-client/types";

const DAY = 24 * 60 * 60 * 1000;

export function isoDay(date: Date): string {
  return date.toISOString().slice(0, 10);
}

export function sprintDays(sprint: Sprint, today: Date = new Date()): string[] {
  const start = sprint.start ? new Date(sprint.start) : today;
  const end = sprint.end ? new Date(sprint.end) : new Date(start.getTime() + 13 * DAY);
  const days: string[] = [];
  for (let time = Date.UTC(start.getUTCFullYear(), start.getUTCMonth(), start.getUTCDate()); time <= end.getTime() && days.length < 60; time += DAY) {
    days.push(isoDay(new Date(time)));
  }
  return days;
}

export function barSpan(entry: DropPlanEntry, days: string[]): { from: number; to: number } | null {
  const first = days[0];
  const last = days[days.length - 1];
  if (!entry.start || !entry.end || first === undefined || last === undefined) return null;
  const from = entry.start < first ? 0 : days.indexOf(entry.start);
  const to = entry.end > last ? days.length - 1 : days.indexOf(entry.end);
  if (from < 0 || to < from) return null;
  return { from: from + 1, to: to + 2 };
}

export function upsertEntry(entries: DropPlanEntry[], issueKey: string, change: Partial<DropPlanEntry>): DropPlanEntry[] {
  const existing = entries.find((entry) => entry.issueKey === issueKey);
  if (!existing) return [...entries, { issueKey, assignee: null, start: null, end: null, dependsOn: [], note: null, ...change }];
  return entries.map((entry) => (entry.issueKey === issueKey ? { ...entry, ...change } : entry));
}

export function removeEntry(entries: DropPlanEntry[], issueKey: string): DropPlanEntry[] {
  return entries.filter((entry) => entry.issueKey !== issueKey).map((entry) => ({ ...entry, dependsOn: entry.dependsOn.filter((key) => key !== issueKey) }));
}

export function startOrder(entries: DropPlanEntry[]): string[] | null {
  const keys = new Set(entries.map((entry) => entry.issueKey));
  const pending = new Map(entries.map((entry) => [entry.issueKey, new Set(entry.dependsOn.filter((key) => keys.has(key)))]));
  const start = new Map(entries.map((entry) => [entry.issueKey, entry.start ?? "9999-12-31"]));
  const order: string[] = [];
  while (pending.size > 0) {
    const free = [...pending.entries()].filter(([, waits]) => waits.size === 0).map(([key]) => key);
    free.sort((a, b) => (start.get(a) ?? "").localeCompare(start.get(b) ?? "") || (a < b ? -1 : a > b ? 1 : 0));
    const next = free[0];
    if (next === undefined) return null;
    order.push(next);
    pending.delete(next);
    for (const waits of pending.values()) waits.delete(next);
  }
  return order;
}

export function planProblems(entries: DropPlanEntry[], issueKeys: string[]): string[] {
  const problems: string[] = [];
  const planned = new Set(entries.map((entry) => entry.issueKey));
  for (const entry of entries) {
    if (!issueKeys.includes(entry.issueKey)) problems.push(`${entry.issueKey} has left the sprint.`);
    if (entry.start && entry.end && entry.end < entry.start) problems.push(`${entry.issueKey} ends before it starts.`);
    problems.push(...entry.dependsOn.flatMap((dependency) => dependencyProblem(entry.issueKey, dependency, planned)));
  }
  if (startOrder(entries) === null) problems.push("The dependencies form a cycle.");
  return problems;
}

function dependencyProblem(issueKey: string, dependency: string, planned: Set<string>): string[] {
  if (dependency === issueKey) return [`${issueKey} cannot depend on itself.`];
  if (!planned.has(dependency)) return [`${issueKey} depends on ${dependency}, which is not planned.`];
  return [];
}

export function nextToStart(order: string[], refinements: RefinementRecord[], started: Set<string>): string | undefined {
  const ready = new Set(refinements.filter((record) => record.verdict === "ready").map((record) => record.issueKey));
  return order.find((key) => ready.has(key) && !started.has(key));
}

export function verdictTone(verdict: string | null | undefined): "good" | "warning" | "critical" | "neutral" {
  return verdict === "ready" ? "good" : verdict === "needs-work" ? "warning" : verdict === "not-ready" ? "critical" : "neutral";
}
