import type { PoolProvider, PoolTier, QuotaSnapshot, QuotaWindow, TierCandidate } from "../../../engine-client/types";
import type { Tone } from "../../../ui/controls";

export { splitList } from "../../../ui/format";

export function poolProblems(providers: PoolProvider[]): string[] {
  const problems: string[] = [];
  const names = new Set<string>();
  for (const provider of providers) {
    const key = provider.name.toLowerCase();
    if (names.has(key)) problems.push(`Provider '${provider.name}' is listed more than once.`);
    names.add(key);
    if (provider.enabled && provider.models.length === 0) problems.push(`Provider '${provider.name}' is enabled but lists no model.`);
    if (provider.enabled && provider.efforts.length === 0) problems.push(`Provider '${provider.name}' is enabled but lists no effort level.`);
  }
  if (!providers.some((provider) => provider.enabled)) problems.push("Enable at least one provider.");
  return problems;
}

export function samePool(a: PoolProvider[], b: PoolProvider[]): boolean {
  return JSON.stringify(a) === JSON.stringify(b);
}

export function quotaLabel(window: QuotaWindow | null, now = new Date()): string {
  if (!window) return "Not reported";
  const used = window.usedPercent === null ? "Usage not reported" : `${String(Math.round(window.usedPercent))}% used`;
  if (!window.resetsAt) return used;
  const resets = new Date(window.resetsAt);
  const sameDay = resets.toDateString() === now.toDateString();
  const time = resets.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
  const when = sameDay ? time : `${resets.toLocaleDateString([], { weekday: "short", day: "numeric", month: "short" })} ${time}`;
  return `${used} · resets ${when}`;
}

export function quotaTone(window: QuotaWindow | null): Tone {
  if (!window || window.usedPercent === null) return "neutral";
  if (window.usedPercent >= 90) return "critical";
  if (window.usedPercent >= 75) return "warning";
  return "good";
}

export function latestQuota(quotas: QuotaSnapshot[], provider: string): QuotaSnapshot | undefined {
  return quotas.find((quota) => quota.provider.toLowerCase() === provider.toLowerCase());
}

export function formatCandidates(candidates: TierCandidate[]): string {
  return candidates.map((c) => `${c.provider} / ${c.model} / ${c.effort}${c.quotaScope ? ` @ ${c.quotaScope}` : ""}`).join("\n");
}

function parseCandidate(line: string): TierCandidate | null {
  const [choice, scope] = line.split("@").map((part) => part.trim());
  const fields = (choice ?? "").split("/").map((part) => part.trim());
  if (fields.length !== 3) return null;
  const [provider, model, effort] = fields as [string, string, string];
  if (!provider || !model || !effort) return null;
  return { provider, model, effort, quotaScope: scope || null };
}

export function parseCandidates(text: string): { candidates: TierCandidate[]; errors: string[] } {
  const candidates: TierCandidate[] = [];
  const errors: string[] = [];
  for (const line of text.split("\n").map((value) => value.trim()).filter(Boolean)) {
    const candidate = parseCandidate(line);
    if (candidate) candidates.push(candidate);
    else errors.push(`"${line}" must read "provider / model / effort", optionally followed by "@ quota-scope".`);
  }
  return { candidates, errors };
}

function candidateProblem(tier: string, c: TierCandidate, providers: PoolProvider[]): string | null {
  const provider = providers.find((p) => p.name.toLowerCase() === c.provider.toLowerCase());
  if (!provider?.enabled) return `${tier}: provider '${c.provider}' is not enabled in the pool.`;
  if (!provider.models.includes(c.model)) return `${tier}: model '${c.model}' is not listed for '${c.provider}'.`;
  if (!provider.efforts.includes(c.effort)) return `${tier}: effort '${c.effort}' is not listed for '${c.provider}'.`;
  return null;
}

export function tierProblems(tiers: PoolTier[], providers: PoolProvider[]): string[] {
  return tiers.flatMap((tier) => tier.candidates.map((c) => candidateProblem(tier.key, c, providers)).filter((problem) => problem !== null));
}

export const tierNames: Record<string, string> = {
  T1: "Lightweight: mechanical tasks, extraction, deterministic verification",
  T2: "Balanced: standard implementation, analysis, code review",
  T3: "Advanced: complex implementation, architecture, debugging",
  T4: "Expert: critical decisions, deep reasoning, conflicting constraints",
};
