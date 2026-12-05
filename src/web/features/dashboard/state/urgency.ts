import type { UrgentItem, UrgentKind } from "../../../engine-client/types";

const order: UrgentKind[] = ["Blocked", "Alert", "Decision", "Approval", "Completion"];
const nouns: Record<UrgentKind, [string, string]> = {
  Blocked: ["blocked run", "blocked runs"],
  Alert: ["alert", "alerts"],
  Decision: ["decision", "decisions"],
  Approval: ["approval", "approvals"],
  Completion: ["completion to confirm", "completions to confirm"],
};

export function urgentHeadline(items: UrgentItem[]): string {
  if (items.length === 0) {
    return "Nothing needs you right now.";
  }

  const parts = order
    .map((kind) => [kind, items.filter((item) => item.kind === kind).length] as const)
    .filter(([, count]) => count > 0)
    .map(([kind, count]) => `${String(count)} ${nouns[kind][count === 1 ? 0 : 1]}`);
  return `${String(items.length)} ${items.length === 1 ? "item needs" : "items need"} you: ${parts.join(", ")}.`;
}
