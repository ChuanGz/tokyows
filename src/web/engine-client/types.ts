export type RunState =
  | "Queued"
  | "Running"
  | "AwaitingApproval"
  | "AwaitingDecision"
  | "AwaitingCompletionConfirmation"
  | "Blocked"
  | "Failed"
  | "Cancelled"
  | "Done";

export interface WorkItem {
  reference: { source: string; key: string };
  title: string;
  description: string;
  url: string | null;
  fields: Record<string, string>;
  comments: { author: string; created: string | null; body: string }[];
}

export interface RunRecord {
  id: string;
  workItem: WorkItem;
  workLabel: string;
  repositoryKey: string;
  workspacePath: string | null;
  flowVersion: string;
  teamVersion: string;
  state: RunState;
  stageKey: string | null;
  stageNumber: number | null;
  stateReason: string | null;
  revision: number;
  startedBy: string;
  createdAt: string;
  updatedAt: string;
  completedAt: string | null;
}

export type AttemptState = "Queued" | "Running" | "Completed" | "Failed" | "NeedsDecision" | "Errored" | "Discarded";

export interface TraceStep {
  step: string;
  approach: string;
  blocker: string | null;
  diagnosis: string | null;
  evidence: string | null;
}

export interface Diagnosis {
  known: boolean;
  cause: string | null;
  rootStageKey: string | null;
  confident: string | null;
  unsure: string | null;
}

export interface Finding {
  text: string;
  severity: string;
  blocking: boolean;
  rootStageKey: string | null;
  criterion: string | null;
}

export interface UsageRecord {
  callRef: string;
  provider: string;
  model: string;
  effort: string | null;
  inputTokens: number | null;
  outputTokens: number | null;
  cacheReadTokens: number | null;
  cacheWriteTokens: number | null;
  durationMs: number;
  costUsd: number | null;
  provenance: "Reported" | "Estimated" | "Unavailable";
}

export interface AttemptResult {
  status: "Completed" | "Failed" | "NeedsDecision" | "Errored";
  summary: string;
  output: string;
  handoff: { goal: string; context: string; expectedOutput: string; openQuestions: string[] } | null;
  criteria: string[];
  affectedAreas: string[];
  interfaceReference: string | null;
  criterionResults: { criterion: string; passed: boolean; evidence: string }[];
  findings: Finding[];
  readyForCompletion: boolean | null;
  trace: TraceStep[];
  diagnosis: Diagnosis | null;
  requestType: RequestType | null;
  unresolvedQuestion: string | null;
  proposal: string | null;
  usage: UsageRecord[];
}

export interface AttemptRecord {
  id: string;
  runId: string;
  stageKey: string;
  stageNumber: number;
  stageName: string;
  round: number;
  area: string | null;
  roleKey: string;
  agentLabel: string;
  goalKey: string;
  trigger: string;
  note: string | null;
  state: AttemptState;
  summary: string | null;
  result: AttemptResult | null;
  createdAt: string;
  startedAt: string | null;
  finishedAt: string | null;
}

export interface GateRecord {
  id: string;
  runId: string;
  gateKey: string;
  stageKey: string;
  attemptId: string;
  status: "Open" | "Approved" | "Rejected";
  summary: string;
  openedAt: string;
  decidedBy: string | null;
  decidedAt: string | null;
  reason: string | null;
  reworkTarget: string | null;
}

export interface DecisionRecord {
  id: string;
  runId: string;
  stageKey: string;
  stageNumber: number;
  kind: "Business" | "LastingImpact";
  question: string;
  recommendation: string;
  reason: string;
  consequence: string;
  options: string[];
  waitingWork: string;
  requestedBy: string;
  status: "Pending" | "Decided";
  choice: string | null;
  note: string | null;
  decidedBy: string | null;
  createdAt: string;
  decidedAt: string | null;
}

export type AlertKind = "Conflict" | "UpstreamRework" | "Blocker" | "Execution";

export interface AlertRecord {
  id: string;
  runId: string;
  kind: AlertKind;
  title: string;
  parties: string;
  workItem: string;
  rootStage: string | null;
  evidence: string;
  impact: string;
  actionNeeded: string;
  status: "Open" | "Resolved";
  occurrences: number;
  createdAt: string;
  updatedAt: string;
  resolvedBy: string | null;
  note: string | null;
}

export type RequestType = "Ideas" | "ProposalDecision";

export interface GuidanceReply {
  requestType: RequestType;
  options: { rank: number; option: string; rationale: string }[];
  verdict: "Approve" | "Revise" | "Reject" | null;
  recommendedNextStep: string;
  rationale: string;
  understandingCheck: string | null;
}

export interface StandInRecord {
  id: string;
  runId: string;
  subjectKind: "decision" | "alert";
  subjectId: string;
  status: "Pending" | "Applied" | "Advice" | "Failed";
  direction: string | null;
  choice: string | null;
  rationale: string | null;
  sources: string[];
  confidence: string | null;
  needsOperator: boolean;
  operatorQuestion: string | null;
  outcome: string | null;
  error: string | null;
  createdAt: string;
  answeredAt: string | null;
}

export interface StandInView {
  enabled: boolean;
  label: string;
  answers: StandInRecord[];
}

export interface GuidanceRecord {
  id: string;
  runId: string;
  stageKey: string;
  attemptId: string;
  requesterLabel: string;
  stageNumber: number;
  stageName: string;
  goal: string;
  purpose: string;
  question: string;
  requestType: RequestType;
  proposal: string | null;
  trace: TraceStep[];
  diagnosis: Diagnosis | null;
  trigger: string;
  status: "Pending" | "Answered" | "Unavailable";
  reply: GuidanceReply | null;
  advisorLabel: string | null;
  feedbackVerdict: string | null;
  feedbackNote: string | null;
  feedbackBy: string | null;
  createdAt: string;
  answeredAt: string | null;
}

export interface HandoffRecord {
  id: string;
  fromStage: string;
  toStage: string;
  senderLabel: string;
  recipientLabel: string;
  goal: string;
  context: string;
  expectedOutput: string;
  openQuestions: string[];
  evidenceIds: string[];
  createdAt: string;
}

export interface QuestionRecord {
  id: string;
  stageKey: string;
  fromLabel: string;
  toRole: string;
  toLabel: string | null;
  question: string;
  answer: string | null;
  blocker: string | null;
  status: "Pending" | "Answered" | "Unresolved";
  createdAt: string;
}

export interface FindingRecord {
  id: string;
  attemptId: string;
  stageKey: string;
  text: string;
  severity: string;
  blocking: boolean;
  rootStage: string | null;
  criterion: string | null;
  disposition: string;
  createdAt: string;
}

export interface NotificationRecord {
  id: string;
  channel: string;
  subject: string;
  status: "Pending" | "Sent" | "Failed";
  error: string | null;
  createdAt: string;
}

export type LessonKind = "decision" | "correction" | "confirmed-advice" | "change-request";

export interface LessonRecord {
  id: string;
  runId: string;
  workLabel: string;
  stageKey: string;
  kind: LessonKind;
  situation: string;
  lesson: string;
  reason: string;
  sourceId: string;
  recordedBy: string;
  createdAt: string;
}

export interface RunDetail {
  run: RunRecord;
  attempts: AttemptRecord[];
  gates: GateRecord[];
  decisions: DecisionRecord[];
  alerts: AlertRecord[];
  guidance: GuidanceRecord[];
  handoffs: HandoffRecord[];
  questions: QuestionRecord[];
  findings: FindingRecord[];
  notifications: NotificationRecord[];
  lessons: LessonRecord[];
}

export type TimelineCategory = "Run" | "Stage" | "Work" | "Handoff" | "Human" | "Escalation" | "Alert";

export interface TimelineEntry {
  seq: number;
  at: string;
  type: string;
  category: TimelineCategory;
  actor: string;
  summary: string;
  details: Record<string, unknown>;
}

export interface EvidenceRecord {
  id: string;
  attemptId: string;
  stageKey: string;
  kind: string;
  title: string;
  content: string;
  producer: string;
  createdAt: string;
}

export interface UsageTotals {
  calls: number;
  inputTokens: number;
  outputTokens: number;
  cacheReadTokens: number;
  durationMs: number;
  costUsd: number | null;
  tokensPartial: boolean;
  costPartial: boolean;
}

export interface UsageGroup {
  key: string;
  totals: UsageTotals;
}

export interface UsageSummary {
  runId: string;
  total: UsageTotals;
  byAgent: UsageGroup[];
  byStage: UsageGroup[];
  byAttempt: UsageGroup[];
}

export type UrgentKind = "Alert" | "Decision" | "Approval" | "Completion" | "Blocked";

export interface UrgentItem {
  kind: UrgentKind;
  alertKind: AlertKind | null;
  runId: string;
  workLabel: string;
  title: string;
  detail: string;
  targetId: string | null;
  revision: number;
  since: string;
}

export interface RunCard {
  runId: string;
  workLabel: string;
  state: RunState;
  stageKey: string | null;
  stageNumber: number | null;
  stateReason: string | null;
  revision: number;
  updatedAt: string;
}

export interface AgentActivity {
  agentLabel: string;
  roleKey: string;
  runId: string;
  stageKey: string;
  stageNumber: number;
  stageName: string;
  area: string | null;
  state: AttemptState;
  summary: string | null;
  updatedAt: string;
}

export interface OverviewSnapshot {
  urgent: UrgentItem[];
  stages: { stageKey: string; number: number; name: string; ownerLabel: string; runs: RunCard[] }[];
  agents: AgentActivity[];
  recentlyFinished: RunCard[];
  generatedAt: string;
}

export interface AgentDescriptor {
  id: string;
  name: string;
  roleKey: string;
  roleTitle: string;
  provider: string;
  model: string;
  effort: string;
  profileVersion: string;
  label: string;
}

export interface Problem {
  subject: string;
  message: string;
}

export interface StageDefinition {
  number: number;
  key: string;
  name: string;
  label: string;
  ownerRole: string | null;
  assignments: Record<string, string>;
  outputKind: string;
  goal: string;
  purpose: string;
  expectedOutput: string;
  needsWorkspace: boolean;
  gateAfter: string | null;
  reworkTargets: string[];
}

export interface FlowDefinition {
  key: string;
  name: string;
  description: string;
  version: string;
  stages: StageDefinition[];
  limits: { failuresBeforeGuidance: number; attemptsAfterGuidance: number; maxReworksPerRun: number; upstreamAlertThreshold: number };
}

export interface Health {
  status: "ready" | "degraded";
  workspace: string;
  operator: string;
  flowProblems: Problem[];
  teamProblems: Problem[];
  integrations: Record<string, boolean>;
}

export interface KnowledgeHit {
  source: string;
  title: string;
  excerpt: string;
  url: string | null;
  updated: string | null;
}

export interface KnowledgeSearch {
  query: string;
  hits: KnowledgeHit[];
  failures: { source: string; kind: string; message: string }[];
}

export type ControlErrorKind = "NotFound" | "Conflict" | "Invalid" | "NotAllowed" | "Unavailable";

export interface ControlResult {
  succeeded: boolean;
  runId: string | null;
  revision: number | null;
  message: string;
  error: ControlErrorKind | null;
}

export type ControlAction = "approve" | "reject" | "decide" | "cancel" | "resume" | "resolve-alert" | "advice-feedback";

export interface RunControl {
  action: ControlAction;
  targetId?: string | undefined;
  choice?: string | undefined;
  note?: string | undefined;
  reworkTarget?: string | undefined;
}

export interface VersionResult<T> {
  succeeded: boolean;
  value: T | null;
  message: string;
  error: "NotFound" | "Conflict" | "Invalid" | "NotAllowed" | "Unavailable" | null;
  problems: string[];
}

export interface PoolProvider {
  name: string;
  enabled: boolean;
  models: string[];
  efforts: string[];
}

export interface PoolVersion {
  version: number;
  createdAt: string;
  actor: string;
  catalog: { providers: PoolProvider[]; tiers: PoolTier[] | null };
}

export interface QuotaWindow {
  usedPercent: number | null;
  resetsAt: string | null;
}

export interface QuotaSnapshot {
  provider: string;
  capturedAt: string;
  fiveHour: QuotaWindow | null;
  weekly: QuotaWindow | null;
  provenance: "Reported" | "Estimated" | "Unavailable";
  detail: string | null;
}

export interface ProviderStatus {
  provider: string;
  available: boolean;
  reason: string | null;
}

export interface PoolView {
  current: PoolVersion;
  status: ProviderStatus[];
  quotas: QuotaSnapshot[];
}

export type PermissionMode = "read-only" | "workspace-run" | "workspace-write";

export interface AgentProfile {
  id: string;
  name: string;
  roleKey: string;
  roleTitle: string;
  provider: string;
  model: string;
  effort: string;
  traits: string;
  style: string;
  skills: string[];
  permissionMode: PermissionMode;
  allowedCommands: string[];
  tools: string[];
  memory: string[];
  profileVersion: string;
  tier: Tier | null;
  minTier: Tier | null;
  maxTier: Tier | null;
}

export interface TeamVersion {
  version: number;
  createdAt: string;
  actor: string;
  notes: string | null;
  agents: AgentProfile[];
}

export interface TeamVersionSummary {
  version: number;
  createdAt: string;
  actor: string;
  notes: string | null;
  agentCount: number;
}

export interface TeamResponse {
  agents: AgentDescriptor[];
  problems: Problem[];
  current: TeamVersion;
  history: TeamVersionSummary[];
}

export type Tier = "T1" | "T2" | "T3" | "T4";

export interface TierCandidate {
  provider: string;
  model: string;
  effort: string;
  quotaScope: string | null;
}

export interface PoolTier {
  key: Tier;
  candidates: TierCandidate[];
}

export interface ModelSelection {
  attemptId: string;
  runId: string;
  roleKey: string;
  tier: Tier | null;
  provider: string;
  model: string;
  effort: string;
  scope: string;
  reason: string;
  outcome: string | null;
  createdAt: string;
}

export interface FlowRevision {
  revision: number;
  version: string;
  flowKey: string;
  createdAt: string;
  actor: string;
  notes: string | null;
  rolledBackFrom: number | null;
}

export interface FlowView {
  active: FlowDefinition;
  problems: Problem[];
  revision: number;
  history: FlowRevision[];
}

export interface SkillVersion {
  skillId: string;
  version: number;
  createdAt: string;
  actor: string;
  notes: string | null;
  instructions: string;
  rolledBackFrom: number | null;
}

export interface SkillEntry {
  skill: SkillVersion;
  usedBy: string[];
}

export interface ConnectionInfo {
  name: string;
  kind: "Repository" | "Platform";
  enabled: boolean;
  location: string;
  members: string[];
  tokenEnv: string | null;
  tokenPresent: boolean;
  permittedOperations: string[];
}

export interface ProbeResult {
  name: string;
  status: "Ok" | "Disabled" | "Misconfigured" | "Unreachable";
  detail: string;
  checkedAt: string;
}

export interface DomainRule {
  key: string;
  name: string;
  repositories: string[];
  paths: string[];
  checklist: string[];
  relationships: string[];
}

export interface DomainProfile {
  version: number;
  createdAt: string;
  actor: string;
  notes: string | null;
  domains: DomainRule[];
}

export interface DomainProfileSummary {
  version: number;
  createdAt: string;
  actor: string;
  notes: string | null;
  domains: number;
}

export interface ConnectionsView {
  connections: ConnectionInfo[];
  rules: DomainProfile;
  history: DomainProfileSummary[];
}

export interface RoutedDomain {
  key: string;
  name: string;
  repositories: string[];
  checklist: string[];
  reason: string;
  related: boolean;
}

export interface ImpactRoute {
  domains: RoutedDomain[];
  paths: string[];
}

export interface Sprint {
  source: string;
  id: string;
  name: string;
  state: string;
  start: string | null;
  end: string | null;
}

export interface SprintIssue {
  reference: { source: string; key: string };
  title: string;
  status: string | null;
  assignee: string | null;
  issueType: string | null;
  blockedBy: string[];
}

export type RefinementVerdict = "ready" | "needs-work" | "not-ready";

export interface RefinementReport {
  verdict: RefinementVerdict;
  summary: string;
  findings: { category: string; severity: string; text: string }[];
  questionsForPo: string[];
  suggestedCriteria: string[];
}

export interface RefinementRecord {
  id: string;
  source: string;
  issueKey: string;
  model: string;
  effort: string;
  state: "Queued" | "Completed" | "Failed";
  verdict: RefinementVerdict | null;
  report: RefinementReport | null;
  research: { provenance: string; sources: string[]; reason: string | null } | null;
  error: string | null;
  durationMs: number | null;
  createdAt: string;
}

export interface DropPlanEntry {
  issueKey: string;
  assignee: string | null;
  start: string | null;
  end: string | null;
  dependsOn: string[];
  note: string | null;
}

export interface DropPlan {
  sprintKey: string;
  revision: number;
  updatedAt: string | null;
  actor: string | null;
  entries: DropPlanEntry[];
}

export interface PlanWarning {
  issueKey: string;
  kind: "stale" | "blocked" | "overdue";
  message: string;
}

export interface SprintBoard {
  sprint: Sprint;
  issues: SprintIssue[];
  refinements: RefinementRecord[];
  plan: DropPlan;
  startOrder: string[];
  warnings: PlanWarning[];
}

export interface SprintsView {
  sprints: Sprint[];
  unavailable: string[];
}

export type GrowthTarget = "agent" | "skill" | "flow";

export interface GrowthSignal {
  key: string;
  kind: "recurring-failure" | "upstream-rework" | "team-lead-correction";
  subject: string;
  count: number;
  runIds: string[];
  examples: string[];
  suggestedTargetKind: GrowthTarget;
  suggestedTargetId: string;
}

export type ProposalStatus = "Draft" | "Evaluating" | "Evaluated" | "EvaluationFailed" | "Approved" | "Active" | "RolledBack" | "Rejected";

export interface ProposalChange {
  instructions?: string | null;
  agent?: AgentProfile | null;
  flow?: FlowDefinition | null;
}

export interface Proposal {
  id: string;
  targetKind: GrowthTarget;
  targetId: string;
  baseVersion: number;
  title: string;
  evidence: string;
  signalKey: string | null;
  change: ProposalChange;
  rubric: string[];
  status: ProposalStatus;
  evaluation: {
    result: { verdict: "better" | "same" | "worse"; beforeScores: number[]; afterScores: number[]; rationale: string; risks: string[] } | null;
    error: string | null;
    inputTokens: number;
    outputTokens: number;
    evaluatedAt: string;
  } | null;
  approvedBy: string | null;
  approvedAt: string | null;
  predecessorVersion: number | null;
  activatedVersion: number | null;
  activatedAt: string | null;
  rolledBackAt: string | null;
  note: string | null;
  revision: number;
  createdBy: string;
  createdAt: string;
  adoption: { countBefore: number; countSince: number; runsSince: number } | null;
}

export interface StageReportEntry {
  fileName: string;
  stagePrefix: "A" | "D" | "Other";
  content: string;
  updatedAt: string;
}

export interface WorkspaceOpenResult {
  allowed: boolean;
  launched: boolean;
  resolvedPath: string | null;
  error: string | null;
}

export interface DoctorCheck {
  category: string;
  name: string;
  status: "Ok" | "Warning" | "Error";
  message: string;
  action: string | null;
}

export interface DoctorReport {
  ready: boolean;
  checks: DoctorCheck[];
  checkedAt: string;
}

export type PermissionStatus = "Pending" | "Granted" | "Rejected" | "Revoked";
export type PermissionScope = "run" | "project";

export interface PermissionRecord {
  id: string;
  runId: string | null;
  attemptId: string | null;
  roleKey: string;
  agentLabel: string;
  kind: "command" | "directory";
  value: string;
  reason: string;
  scope: PermissionScope;
  status: PermissionStatus;
  requestedBy: string;
  requestedAt: string;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionNote: string | null;
  revokedBy: string | null;
  revokedAt: string | null;
  revokeReason: string | null;
}

export interface PermissionResult {
  succeeded: boolean;
  permission: PermissionRecord | null;
  message: string;
  error: string | null;
}
