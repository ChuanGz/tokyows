import type { DomainRule, ProbeResult } from "../../../engine-client/types";

export function lines(text: string): string[] {
  return text
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter((line) => line.length > 0);
}

export function emptyRule(existing: DomainRule[], repository: string): DomainRule {
  let n = existing.length + 1;
  while (existing.some((rule) => rule.key === `domain-${String(n)}`)) n += 1;
  return { key: `domain-${String(n)}`, name: "", repositories: repository ? [repository] : [], paths: [], checklist: [], relationships: [] };
}

export function removeRule(rules: DomainRule[], key: string): DomainRule[] {
  return rules.filter((rule) => rule.key !== key).map((rule) => ({ ...rule, relationships: rule.relationships.filter((related) => related !== key) }));
}

export function renameRule(rules: DomainRule[], from: string, to: string): DomainRule[] {
  return rules.map((rule) => ({
    ...rule,
    key: rule.key === from ? to : rule.key,
    relationships: rule.relationships.map((related) => (related === from ? to : related)),
  }));
}

export function rulesProblems(rules: DomainRule[], repositories: string[]): string[] {
  const problems: string[] = [];
  const keys = new Set<string>();
  for (const rule of rules) {
    if (keys.has(rule.key)) problems.push(`Domain '${rule.key}' is listed more than once.`);
    keys.add(rule.key);
    problems.push(...ruleProblems(rule, repositories));
  }
  for (const rule of rules) {
    problems.push(...rule.relationships.filter((related) => !keys.has(related)).map((related) => `${rule.key}: related domain '${related}' does not exist.`));
  }
  return problems;
}

function ruleProblems(rule: DomainRule, repositories: string[]): string[] {
  const label = rule.key || "A domain";
  const problems: string[] = [];
  if (!/^[a-z0-9][a-z0-9-]{0,62}$/.test(rule.key)) problems.push(`${label}: the key must be lowercase letters, digits, and dashes.`);
  if (!rule.name.trim()) problems.push(`${label} needs a name.`);
  if (rule.repositories.length === 0) problems.push(`${label} names no repository.`);
  problems.push(...rule.repositories.filter((repository) => !repositories.includes(repository)).map((repository) => `${label}: repository '${repository}' is not configured.`));
  problems.push(...rule.paths.flatMap((path) => pathProblem(label, path)));
  if (rule.checklist.length === 0) problems.push(`${label} needs at least one checklist item.`);
  return problems;
}

function pathProblem(label: string, path: string): string[] {
  if (/(^|[/^\\])\.\.([/\\]|$)/.test(path)) return [`${label}: '${path}' points outside the repository.`];
  if (!validRegex(path)) return [`${label}: '${path}' is not a valid regular expression.`];
  return [];
}

export function sameRules(a: DomainRule[], b: DomainRule[]): boolean {
  return JSON.stringify(a) === JSON.stringify(b);
}

export function probeTone(probe: ProbeResult | undefined): "good" | "warning" | "critical" | "neutral" {
  switch (probe?.status) {
    case "Ok":
      return "good";
    case "Disabled":
      return "neutral";
    case "Misconfigured":
      return "warning";
    case "Unreachable":
      return "critical";
    default:
      return "neutral";
  }
}

function validRegex(pattern: string): boolean {
  try {
    new RegExp(pattern);
    return true;
  } catch {
    return false;
  }
}
