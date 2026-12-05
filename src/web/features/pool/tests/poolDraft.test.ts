import { describe, expect, it } from "vitest";
import { formatCandidates, parseCandidates, poolProblems, quotaLabel, quotaTone, splitList, tierProblems } from "../state/poolDraft";

describe("splitList", () => {
  it("splits on commas and lines, trims, and drops blanks and repeats", () => {
    expect(splitList(" claude-opus-5-5, claude-sonnet-5-5\n\nCLAUDE-OPUS-5-5 ,")).toEqual(["claude-opus-5-5", "claude-sonnet-5-5"]);
  });
});

describe("poolProblems", () => {
  it("flags enabled providers without models or efforts, duplicates, and an empty pool", () => {
    expect(
      poolProblems([
        { name: "claude", enabled: true, models: [], efforts: ["low"] },
        { name: "Claude", enabled: false, models: ["x"], efforts: [] },
      ]),
    ).toEqual(["Provider 'claude' is enabled but lists no model.", "Provider 'Claude' is listed more than once."]);
    expect(poolProblems([{ name: "codex", enabled: false, models: [], efforts: [] }])).toEqual(["Enable at least one provider."]);
  });
});

describe("quota", () => {
  it("labels reported and unreported windows", () => {
    const now = new Date(2026, 11, 3, 10, 0);
    expect(quotaLabel(null, now)).toBe("Not reported");
    expect(quotaLabel({ usedPercent: 58.4, resetsAt: null }, now)).toBe("58% used");
    expect(quotaLabel({ usedPercent: 12, resetsAt: new Date(2026, 11, 3, 15, 0).toISOString() }, now)).toMatch(/^12% used · resets /);
  });

  it("warns as a window fills", () => {
    expect(quotaTone({ usedPercent: 50, resetsAt: null })).toBe("good");
    expect(quotaTone({ usedPercent: 80, resetsAt: null })).toBe("warning");
    expect(quotaTone({ usedPercent: 95, resetsAt: null })).toBe("critical");
    expect(quotaTone({ usedPercent: null, resetsAt: null })).toBe("neutral");
  });
});

describe("tier candidates", () => {
  it("round-trips lines with and without a quota scope and reports bad lines", () => {
    const parsed = parseCandidates("claude / claude-opus-5-5 / high @ team-account\ncodex / gpt-6-astra / medium\nbroken line");
    expect(parsed.candidates).toEqual([
      { provider: "claude", model: "claude-opus-5-5", effort: "high", quotaScope: "team-account" },
      { provider: "codex", model: "gpt-6-astra", effort: "medium", quotaScope: null },
    ]);
    expect(parsed.errors).toHaveLength(1);
    expect(formatCandidates(parsed.candidates)).toBe("claude / claude-opus-5-5 / high @ team-account\ncodex / gpt-6-astra / medium");
  });

  it("flags candidates outside the pool", () => {
    const providers = [{ name: "claude", enabled: true, models: ["claude-opus-5-5"], efforts: ["high"] }];
    expect(tierProblems([{ key: "T3", candidates: [{ provider: "claude", model: "claude-opus-5-5", effort: "max", quotaScope: null }] }], providers)).toEqual([
      "T3: effort 'max' is not listed for 'claude'.",
    ]);
  });
});
