import type {
  DoctorReport,
  StandInView,
  AgentProfile,
  ControlResult,
  EvidenceRecord,
  FlowDefinition,
  FlowView,
  Health,
  KnowledgeSearch,
  LessonRecord,
  ModelSelection,
  PermissionRecord,
  PermissionResult,
  PermissionScope,
  OverviewSnapshot,
  PoolProvider,
  PoolTier,
  PoolVersion,
  PoolView,
  Problem,
  QuotaSnapshot,
  RunControl,
  RunDetail,
  RunRecord,
  StageReportEntry,
  WorkspaceOpenResult,
  SkillEntry,
  SkillVersion,
  TeamResponse,
  TeamVersion,
  TimelineEntry,
  UsageSummary,
  VersionResult,
  ConnectionsView,
  DomainProfile,
  DomainRule,
  ImpactRoute,
  ProbeResult,
  DropPlan,
  DropPlanEntry,
  RefinementRecord,
  SprintBoard,
  SprintsView,
  GrowthSignal,
  GrowthTarget,
  Proposal,
  ProposalChange,
} from "./types";
import { writeHeaders } from "./writeHeaders";

export class EngineError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }
}

async function get<T>(path: string): Promise<T> {
  const response = await fetch(path, { headers: { Accept: "application/json" } });
  if (!response.ok) {
    throw new EngineError(`${String(response.status)} ${response.statusText} for ${path}`, response.status);
  }
  return (await response.json()) as T;
}

async function command(path: string, body: unknown): Promise<ControlResult> {
  const response = await fetch(path, {
    method: "POST",
    headers: writeHeaders(),
    body: JSON.stringify(body),
  });
  try {
    return (await response.json()) as ControlResult;
  } catch {
    return { succeeded: false, runId: null, revision: null, message: `${String(response.status)} ${response.statusText}`, error: "Unavailable" };
  }
}

async function save<T>(path: string, body: unknown, method: "PUT" | "POST" = "PUT"): Promise<VersionResult<T>> {
  const response = await fetch(path, {
    method,
    headers: writeHeaders(),
    body: JSON.stringify(body),
  });
  try {
    return (await response.json()) as VersionResult<T>;
  } catch {
    return { succeeded: false, value: null, message: `${String(response.status)} ${response.statusText}`, error: "Unavailable", problems: [] };
  }
}

async function send<T extends { message: string }>(path: string, body: unknown): Promise<T> {
  const response = await fetch(path, { method: "POST", headers: writeHeaders(), body: JSON.stringify(body) });
  try {
    return (await response.json()) as T;
  } catch {
    throw new EngineError(`${String(response.status)} ${response.statusText} for ${path}`, response.status);
  }
}

async function post<T>(path: string, body: unknown): Promise<T> {
  const response = await fetch(path, {
    method: "POST",
    headers: writeHeaders(),
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    throw new EngineError(`${String(response.status)} ${response.statusText} for ${path}`, response.status);
  }
  return (await response.json()) as T;
}

export const newRequestId = (): string => crypto.randomUUID();

export const engine = {
  health: () => get<Health>("/api/health"),
  doctor: () => get<DoctorReport>("/api/doctor"),
  overview: () => get<OverviewSnapshot>("/api/overview"),
  team: () => get<TeamResponse>("/api/team"),
  saveTeam: (expectedVersion: number, agents: AgentProfile[], notes: string, requestId = newRequestId()) =>
    save<TeamVersion>("/api/team", { requestId, expectedVersion, notes, agents }),
  pool: () => get<PoolView>("/api/pool"),
  standIn: (runId: string) => get<StandInView>(`/api/standin/answers?runId=${encodeURIComponent(runId)}`),
  selections: (runId: string) => get<ModelSelection[]>(`/api/runs/${encodeURIComponent(runId)}/selections`),
  savePool: (expectedVersion: number, providers: PoolProvider[], tiers: PoolTier[], requestId = newRequestId()) =>
    save<PoolVersion>("/api/pool", { requestId, expectedVersion, catalog: { providers, tiers } }),
  probeQuota: (provider?: string) => post<QuotaSnapshot[]>("/api/pool/probe-quota", { provider: provider ?? null }),
  flow: () => get<FlowView>("/api/flow"),
  validateFlow: (definition: FlowDefinition) => post<Problem[]>("/api/flow/validate", definition),
  activateFlow: (expectedRevision: number, definition: FlowDefinition, notes: string, requestId = newRequestId()) =>
    save<FlowView>("/api/flow", { requestId, expectedRevision, definition, notes }),
  rollbackFlow: (expectedRevision: number, toRevision: number, requestId = newRequestId()) =>
    save<FlowView>("/api/flow/rollback", { requestId, expectedRevision, toRevision, notes: null }, "POST"),
  connections: () => get<ConnectionsView>("/api/connections"),
  probeConnection: (name: string) => post<ProbeResult>(`/api/connections/${encodeURIComponent(name)}/probe`, {}),
  saveDomainRules: (expectedVersion: number, domains: DomainRule[], notes: string, requestId = newRequestId()) =>
    save<DomainProfile>("/api/connections/rules", { requestId, expectedVersion, notes, domains }),
  previewRoute: (repositoryKey: string, text: string) => post<ImpactRoute>("/api/connections/route", { repositoryKey, paths: [], text }),
  sprints: () => get<SprintsView>("/api/work/sprints"),
  sprintBoard: (sprintKey: string) => get<VersionResult<SprintBoard>>(`/api/work/sprints/${encodeURIComponent(sprintKey)}`).then((result) => result.value as SprintBoard),
  refine: (source: string, issueKeys: string[], model?: string, effort?: string, requestId = newRequestId()) =>
    save<RefinementRecord[]>("/api/work/refinements", { requestId, source, issueKeys, model: model || null, effort: effort || null }, "POST"),
  refinements: (issueKey: string) => get<RefinementRecord[]>(`/api/work/refinements/${encodeURIComponent(issueKey)}`),
  saveDropPlan: (sprintKey: string, expectedRevision: number, entries: DropPlanEntry[], requestId = newRequestId()) =>
    save<DropPlan>(`/api/work/drop-plans/${encodeURIComponent(sprintKey)}`, { requestId, expectedRevision, entries }),
  growthSignals: () => get<GrowthSignal[]>("/api/growth/signals"),
  proposals: () => get<Proposal[]>("/api/growth/proposals"),
  createProposal: (targetKind: GrowthTarget, targetId: string, title: string, evidence: string, change: ProposalChange, signalKey: string | null, requestId = newRequestId()) =>
    save<Proposal>("/api/growth/proposals", { requestId, targetKind, targetId, title, evidence, change, signalKey, rubric: null }, "POST"),
  proposalAction: (id: string, action: "evaluate" | "approve" | "reject" | "activate" | "rollback", expectedRevision: number, note?: string, requestId = newRequestId()) =>
    save<Proposal>(`/api/growth/proposals/${encodeURIComponent(id)}/${action}`, { requestId, expectedRevision, note: note ?? null }, "POST"),
  skills: () => get<SkillEntry[]>("/api/skills"),
  skillHistory: (skillId: string) => get<SkillVersion[]>(`/api/skills/${encodeURIComponent(skillId)}/history`),
  saveSkill: (skillId: string, expectedVersion: number, instructions: string, notes: string, requestId = newRequestId()) =>
    save<SkillVersion>(`/api/skills/${encodeURIComponent(skillId)}`, { requestId, skillId, expectedVersion, instructions, notes }),
  rollbackSkill: (skillId: string, expectedVersion: number, toVersion: number, requestId = newRequestId()) =>
    save<SkillVersion>(`/api/skills/${encodeURIComponent(skillId)}/rollback`, { requestId, skillId, expectedVersion, toVersion, notes: null }, "POST"),
  runs: () => get<RunRecord[]>("/api/runs"),
  run: (runId: string) => get<RunDetail>(`/api/runs/${encodeURIComponent(runId)}`),
  timeline: (runId: string, after = 0) => get<TimelineEntry[]>(`/api/runs/${encodeURIComponent(runId)}/timeline?after=${String(after)}`),
  evidence: (runId: string) => get<EvidenceRecord[]>(`/api/runs/${encodeURIComponent(runId)}/evidence`),
  reports: (runId: string) => get<StageReportEntry[]>(`/api/runs/${encodeURIComponent(runId)}/reports`),
  openWorkspace: (runId: string, target: "vscode" | "explorer") =>
    post<WorkspaceOpenResult>(`/api/runs/${encodeURIComponent(runId)}/open-workspace`, { target }),
  usage: (runId: string) => get<UsageSummary>(`/api/runs/${encodeURIComponent(runId)}/usage`),
  knowledge: (query: string) => get<KnowledgeSearch>(`/api/knowledge?q=${encodeURIComponent(query)}`),
  lessons: () => get<LessonRecord[]>("/api/knowledge/lessons"),
  startRun: (source: string, key: string, requestId = newRequestId(), repositoryKey: string | null = null) => command("/api/runs", { source, key, requestId, repositoryKey }),
  permissions: (runId: string) => get<{ permissions: PermissionRecord[] }>(`/api/permissions?runId=${encodeURIComponent(runId)}`).then((view) => view.permissions),
  decidePermission: (id: string, grant: boolean, scope: PermissionScope, note: string | null) =>
    send<PermissionResult>(`/api/permissions/${encodeURIComponent(id)}/decide`, { grant, scope, value: null, note }),
  revokePermission: (id: string, reason: string | null) => send<PermissionResult>(`/api/permissions/${encodeURIComponent(id)}/revoke`, { reason }),
  control: (runId: string, revision: number, control: RunControl, requestId = newRequestId()) =>
    command(`/api/runs/${encodeURIComponent(runId)}/controls`, { ...control, expectedRevision: revision, requestId }),
};
