export interface Agent {
  id: string;
  name: string;
  roleKey: string;
  roleTitle: string;
  label: string;
}

export interface AgentActivity {
  agentLabel: string;
  roleKey: string;
  runId: string;
  stageName: string;
  area: string | null;
  state: "Queued" | "Running" | "Completed" | "Failed" | "NeedsDecision" | "Errored" | "Discarded";
  summary: string | null;
  updatedAt: string;
}

export interface RunCard {
  runId: string;
  workLabel: string;
  state: string;
  stageKey: string | null;
}

export interface FeedEvent {
  seq: number;
  runId: string;
  at: string;
  type: string;
  actor: string;
  summary: string;
  details: Record<string, unknown>;
}

export interface FeedSnapshot {
  agents: Agent[];
  activity: AgentActivity[];
  runs: RunCard[];
  events: FeedEvent[];
  receivedAt: Date;
}

export type FeedStatus = { kind: "connecting" } | { kind: "live"; snapshot: FeedSnapshot } | { kind: "unavailable"; reason: string; last?: FeedSnapshot | undefined };

interface Overview {
  stages: { runs: RunCard[] }[];
  agents: AgentActivity[];
}

const maxEvents = 60;

async function get<T>(path: string): Promise<T> {
  const response = await fetch(path, { headers: { Accept: "application/json" } });
  if (!response.ok) {
    throw new Error(`${String(response.status)} ${response.statusText}`);
  }
  return (await response.json()) as T;
}

export function startFeed(onStatus: (status: FeedStatus) => void, intervalMs = 2000): () => void {
  let stopped = false;
  let last: FeedSnapshot | undefined;
  let agents: Agent[] = [];
  const lastSeq = new Map<string, number>();
  const events: FeedEvent[] = [];

  async function collect(runId: string) {
    const fresh = await get<Omit<FeedEvent, "runId">[]>(`/api/runs/${encodeURIComponent(runId)}/timeline?after=${String(lastSeq.get(runId) ?? 0)}`);
    const newest = fresh.at(-1);
    if (!newest) return;
    lastSeq.set(runId, newest.seq);
    events.push(...fresh.map((event) => ({ ...event, runId })));
  }

  async function tick() {
    try {
      if (agents.length === 0) {
        agents = (await get<{ agents: Agent[] }>("/api/team")).agents;
      }

      const overview = await get<Overview>("/api/overview");
      const runs = overview.stages.flatMap((stage) => stage.runs);
      for (const run of runs) {
        await collect(run.runId);
      }
      events.sort((a, b) => a.at.localeCompare(b.at));
      events.splice(0, Math.max(0, events.length - maxEvents));

      last = { agents, activity: overview.agents, runs, events: [...events], receivedAt: new Date() };
      if (!stopped) onStatus({ kind: "live", snapshot: last });
    } catch (reason) {
      if (!stopped) onStatus({ kind: "unavailable", reason: reason instanceof Error ? reason.message : String(reason), last });
    }
  }

  void tick();
  const timer = window.setInterval(() => void tick(), intervalMs);
  return () => {
    stopped = true;
    window.clearInterval(timer);
  };
}
