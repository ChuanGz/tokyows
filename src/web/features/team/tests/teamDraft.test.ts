import { describe, expect, it } from "vitest";
import type { AgentProfile, PoolProvider } from "../../../engine-client/types";
import { changedAgents, coreSkillsFor, parseSkillList, switchProvider, teamProblems, withTier } from "../state/teamDraft";

const claude: PoolProvider = { name: "claude", enabled: true, models: ["claude-sonnet-5-5", "claude-opus-5-5"], efforts: ["low", "medium", "high"] };
const codex: PoolProvider = { name: "codex", enabled: true, models: ["gpt-6-astra"], efforts: ["medium", "xhigh"] };

const ren: AgentProfile = {
  id: "ren",
  name: "Ren",
  roleKey: "analyst",
  roleTitle: "Analyst",
  provider: "claude",
  model: "claude-sonnet-5-5",
  effort: "medium",
  traits: "",
  style: "",
  skills: ["analyze"],
  permissionMode: "read-only",
  allowedCommands: [],
  tools: [],
  memory: [],
  profileVersion: "t1+abc",
  tier: "T2",
  minTier: "T2",
  maxTier: "T4",
};

describe("teamProblems", () => {
  it("accepts a team inside the pool", () => {
    expect(teamProblems([ren], [claude])).toEqual([]);
  });

  it("rejects models and efforts outside the pool and duplicate roles", () => {
    const problems = teamProblems([{ ...ren, model: "gpt-2", effort: "max" }, { ...ren, id: "ren-2" }], [claude]);
    expect(problems).toContain("Ren · Analyst: model 'gpt-2' is not in the pool for 'claude'.");
    expect(problems).toContain("Ren · Analyst: effort 'max' is not allowed for 'claude'.");
    expect(problems).toContain("Role 'analyst' has 2 Agents. Each role needs exactly one Agent.");
  });
});

describe("changedAgents", () => {
  it("ignores the profile version and reports edited Agents", () => {
    expect(changedAgents([ren], [{ ...ren, profileVersion: "t2+def" }])).toEqual([]);
    expect(changedAgents([ren], [{ ...ren, effort: "high" }])).toEqual(["ren"]);
  });
});

describe("switchProvider", () => {
  it("keeps allowed settings and otherwise picks the provider's first model and effort", () => {
    expect(switchProvider(ren, codex)).toMatchObject({ provider: "codex", model: "gpt-6-astra", effort: "medium" });
    expect(switchProvider({ ...ren, effort: "low" }, codex).effort).toBe("medium");
  });
});

describe("tier policy", () => {
  it("clears the whole policy for own-model-only and checks min ≤ tier ≤ max", () => {
    expect(withTier(ren, "tier", "")).toMatchObject({ tier: null, minTier: null, maxTier: null });
    expect(withTier({ ...ren, tier: null, minTier: null, maxTier: null }, "tier", "T3")).toMatchObject({ tier: "T3", minTier: "T1", maxTier: "T4" });
    expect(teamProblems([{ ...ren, tier: "T1" }], [claude])).toEqual(["Ren · Analyst: the tier T1 must lie within T2–T4."]);
  });
});

describe("custom skill assignment", () => {
  it("normalizes separators, whitespace, the .md suffix and duplicates", () => {
    expect(parseSkillList("a.md, b;c\nA.MD   d.md")).toEqual(["a", "b", "c", "d"]);
    expect(parseSkillList("  ,; ")).toEqual([]);
  });

  it("reports unknown and reserved core skill ids before saving", () => {
    const verifier = { ...ren, roleKey: "verifier", skills: ["verifier-core", "missing"] };
    const problems = teamProblems([verifier], [claude], ["verifier-core"]);
    expect(problems.some((problem) => problem.includes("skill 'missing' is not in the Skills library"))).toBe(true);
    expect(problems.some((problem) => problem.includes("mandatory core skill"))).toBe(true);
    expect(teamProblems([{ ...verifier, skills: [] }], [claude], [])).toEqual([]);
  });

  it("names the shared core for every role and the role core where one exists", () => {
    expect(coreSkillsFor("verifier").map((skill) => skill.id)).toEqual(["team-communication", "verifier-core"]);
    expect(coreSkillsFor("analyst").map((skill) => skill.id)).toEqual(["team-communication", "analyst-core"]);
    expect(coreSkillsFor("architect").map((skill) => skill.id)).toEqual(["team-communication", "architect-core"]);
    expect(coreSkillsFor("backend-engineer").map((skill) => skill.id)).toEqual(["team-communication", "backend-core"]);
    expect(coreSkillsFor("frontend-engineer").map((skill) => skill.id)).toEqual(["team-communication", "frontend-core"]);
    expect(coreSkillsFor("reviewer").map((skill) => skill.id)).toEqual(["team-communication", "reviewer-core"]);
    expect(coreSkillsFor("team-lead").map((skill) => skill.id)).toEqual(["team-communication"]);
  });
});
