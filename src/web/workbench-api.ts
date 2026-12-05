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

type Assignment = "primary" | "backup";

interface TeamSeat {
  key: string;
  role: string;
  assignment: Assignment;
}

export interface TeamRoster {
  revision: number;
  seats: TeamSeat[];
}

function isTeamSeat(value: unknown): value is TeamSeat {
  return isObject(value) && typeof value.key === "string" && typeof value.role === "string" &&
    (value.assignment === "primary" || value.assignment === "backup");
}

function isTeam(value: unknown): value is TeamRoster {
  return isObject(value) && typeof value.revision === "number" &&
    Array.isArray(value.seats) && value.seats.every(isTeamSeat);
}

export function loadTeam(signal: AbortSignal): Promise<TeamRoster> {
  return readJson("/api/team", { signal }, isTeam);
}

export function assignSeat(role: string, revision: number, assignment: Assignment, signal: AbortSignal): Promise<TeamRoster> {
  return readJson("/api/team/" + encodeURIComponent(role), jsonRequest("PUT", { revision, assignment }, signal), isTeam);
}

interface PoolCandidate {
  key: string;
  label: string;
  available: boolean;
}

export interface PoolView {
  revision: number;
  selected: string | null;
  candidates: PoolCandidate[];
}

function isCandidate(value: unknown): value is PoolCandidate {
  return isObject(value) && typeof value.key === "string" && typeof value.label === "string" &&
    typeof value.available === "boolean";
}

function isPool(value: unknown): value is PoolView {
  return isObject(value) && typeof value.revision === "number" &&
    (value.selected === null || typeof value.selected === "string") &&
    Array.isArray(value.candidates) && value.candidates.every(isCandidate);
}

export function loadPool(signal: AbortSignal): Promise<PoolView> {
  return readJson("/api/pool", { signal }, isPool);
}

export function saveCandidate(key: string, revision: number, available: boolean, signal: AbortSignal): Promise<PoolView> {
  return readJson("/api/pool/" + encodeURIComponent(key), jsonRequest("PUT", { revision, available }, signal), isPool);
}

type StationState = "idle" | "waiting" | "blocked" | "complete" | "closed";

export interface OfficeStation {
  key: string;
  role: string;
  assignment: Assignment;
  state: StationState;
  work: string | null;
}

export interface OfficeView {
  stations: OfficeStation[];
}

const stationStates = new Set<string>(["idle", "waiting", "blocked", "complete", "closed"]);

function isStation(value: unknown): value is OfficeStation {
  return isObject(value) && typeof value.state === "string" && stationStates.has(value.state) &&
    (typeof value.work === "string" || value.work === null) && isTeamSeat(value);
}

function isOffice(value: unknown): value is OfficeView {
  return isObject(value) && Array.isArray(value.stations) && value.stations.every(isStation);
}

export function loadOffice(signal: AbortSignal): Promise<OfficeView> {
  return readJson("/api/office", { signal }, isOffice);
}

interface GrowthEvidence {
  runId: string;
  attemptId: string;
  title: string;
  evidence: string;
}

interface GrowthProposal {
  id: string;
  source: GrowthEvidence;
  change: string;
  accepted: boolean | null;
}

export interface GrowthView {
  sources: GrowthEvidence[];
  proposals: GrowthProposal[];
}

function isGrowthEvidence(value: unknown): value is GrowthEvidence {
  return isObject(value) && typeof value.runId === "string" && typeof value.attemptId === "string" &&
    typeof value.title === "string" && typeof value.evidence === "string";
}

function isGrowthProposal(value: unknown): value is GrowthProposal {
  return isObject(value) && typeof value.id === "string" && isGrowthEvidence(value.source) &&
    typeof value.change === "string" && (typeof value.accepted === "boolean" || value.accepted === null);
}

function isGrowth(value: unknown): value is GrowthView {
  return isObject(value) && Array.isArray(value.sources) && value.sources.every(isGrowthEvidence) &&
    Array.isArray(value.proposals) && value.proposals.every(isGrowthProposal);
}

export function loadGrowth(signal: AbortSignal): Promise<GrowthView> {
  return readJson("/api/growth", { signal }, isGrowth);
}

export function draftGrowth(runId: string, change: string, signal: AbortSignal): Promise<GrowthProposal> {
  return readJson("/api/growth/proposals", jsonRequest("POST", { runId, change }, signal), isGrowthProposal);
}

export function reviewGrowth(id: string, accepted: boolean, signal: AbortSignal): Promise<GrowthProposal> {
  return readJson("/api/growth/proposals/" + encodeURIComponent(id) + "/decision",
    jsonRequest("POST", { accepted }, signal), isGrowthProposal);
}
