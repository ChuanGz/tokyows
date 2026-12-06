import type { AgentProfile, PoolProvider } from "../../../engine-client/types";

function agentLabel(agent: AgentProfile): string {
  const title = agent.roleTitle.trim() || agent.roleKey;
  const name = agent.name.trim();
  return name ? `${name} · ${title}` : title;
}

function providerProblems(agent: AgentProfile, providers: PoolProvider[]): string[] {
  const provider = providers.find((candidate) => candidate.name.toLowerCase() === agent.provider.toLowerCase());
  if (!provider) return [`provider '${agent.provider}' is not in the pool.`];
  if (!provider.enabled) return [`provider '${agent.provider}' is disabled in the pool.`];
  const problems: string[] = [];
  if (!provider.models.includes(agent.model)) problems.push(`model '${agent.model}' is not in the pool for '${agent.provider}'.`);
  if (!provider.efforts.includes(agent.effort)) problems.push(`effort '${agent.effort}' is not allowed for '${agent.provider}'.`);
  return problems;
}

const coreVersion = "core-2";
const roleCores: Record<string, string> = { verifier: "verifier-core", analyst: "analyst-core", architect: "architect-core", "backend-engineer": "backend-core", "frontend-engineer": "frontend-core", reviewer: "reviewer-core" };

export function coreSkillsFor(roleKey: string): { id: string; version: string }[] {
  const role = roleCores[roleKey];
  return [{ id: "team-communication", version: coreVersion }, ...(role ? [{ id: role, version: coreVersion }] : [])];
}

export function parseSkillList(text: string): string[] {
  const seen = new Set<string>();
  const ids: string[] = [];
  for (const raw of text.split(/[\s,;]+/)) {
    const id = raw.trim().replace(/\.md$/i, "");
    if (id && !seen.has(id.toLowerCase())) {
      seen.add(id.toLowerCase());
      ids.push(id);
    }
  }
  return ids;
}

export function unknownSkills(skills: string[], known: string[] | undefined): string[] {
  if (!known) return [];
  const library = new Set(known);
  return skills.filter((skill) => !library.has(skill));
}

function skillProblems(agent: AgentProfile, known: string[] | undefined): string[] {
  const unknown = unknownSkills(agent.skills, known);
  const core = coreSkillsFor(agent.roleKey).map((skill) => skill.id);
  const collisions = agent.skills.filter((skill) => core.includes(skill.toLowerCase()));
  return [
    ...unknown.map((skill) => `skill '${skill}' is not in the Skills library. Add ${skill}.md to the skills directory or create it on the Skills screen, then reload.`),
    ...collisions.map((skill) => `'${skill}' is a mandatory core skill. It is always active and cannot be assigned as a custom skill.`),
  ];
}

function agentProblems(agent: AgentProfile, providers: PoolProvider[], known: string[] | undefined): string[] {
  const problems: string[] = [];
  if (!agent.name.trim() && agent.roleKey !== "team-lead") problems.push("a name is required.");
  if (!agent.roleTitle.trim()) problems.push("a role title is required.");
  const range = tierRangeProblem(agent);
  if (range) problems.push(range);
  return [...problems, ...providerProblems(agent, providers), ...skillProblems(agent, known)];
}

export function teamProblems(agents: AgentProfile[], providers: PoolProvider[], known?: string[]): string[] {
  const roles = new Map<string, number>();
  for (const agent of agents) roles.set(agent.roleKey, (roles.get(agent.roleKey) ?? 0) + 1);
  const problems = agents.flatMap((agent) => agentProblems(agent, providers, known).map((problem) => `${agentLabel(agent)}: ${problem}`));
  const duplicates = [...roles].filter(([, count]) => count > 1).map(([role, count]) => `Role '${role}' has ${String(count)} Agents. Each role needs exactly one Agent.`);
  return [...problems, ...duplicates];
}

export function changedAgents(saved: AgentProfile[], draft: AgentProfile[]): string[] {
  const byId = new Map(saved.map((agent) => [agent.id, JSON.stringify({ ...agent, profileVersion: "" })]));
  return draft.filter((agent) => byId.get(agent.id) !== JSON.stringify({ ...agent, profileVersion: "" })).map((agent) => agent.id);
}

export function switchProvider(agent: AgentProfile, provider: PoolProvider): AgentProfile {
  return {
    ...agent,
    provider: provider.name,
    model: provider.models.includes(agent.model) ? agent.model : (provider.models[0] ?? ""),
    effort: provider.efforts.includes(agent.effort) ? agent.effort : (provider.efforts[0] ?? ""),
  };
}

const tierOrder = ["T1", "T2", "T3", "T4"];

export function withTier(agent: AgentProfile, field: "tier" | "minTier" | "maxTier", value: string): AgentProfile {
  if (field === "tier" && !value) return { ...agent, tier: null, minTier: null, maxTier: null };
  const next = { ...agent, [field]: value || null };
  if (next.tier && !next.minTier) next.minTier = "T1";
  if (next.tier && !next.maxTier) next.maxTier = "T4";
  return next;
}

export function tierRangeProblem(agent: AgentProfile): string | null {
  if (!agent.tier && !agent.minTier && !agent.maxTier) return null;
  const rank = (value: string | null) => tierOrder.indexOf(value ?? "");
  const tier = rank(agent.tier);
  const min = rank(agent.minTier);
  const max = rank(agent.maxTier);
  if (tier < 0 || min < 0 || max < 0) return "set a tier, a minimum, and a maximum.";
  return min <= tier && tier <= max ? null : `the tier ${String(agent.tier)} must lie within ${String(agent.minTier)}–${String(agent.maxTier)}.`;
}
