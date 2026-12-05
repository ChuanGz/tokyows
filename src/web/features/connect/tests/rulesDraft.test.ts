import { describe, expect, it } from "vitest";
import type { DomainRule } from "../../../engine-client/types";
import { emptyRule, lines, removeRule, renameRule, rulesProblems } from "../state/rulesDraft";

const api: DomainRule = { key: "api", name: "API", repositories: ["cm"], paths: ["^backend/src/"], checklist: ["Version the DTO."], relationships: ["ui"] };
const ui: DomainRule = { key: "ui", name: "UI", repositories: ["cm"], paths: [], checklist: ["Update the form."], relationships: [] };

describe("domain rules draft", () => {
  it("accepts a valid pair of related domains", () => {
    expect(rulesProblems([api, ui], ["cm"])).toEqual([]);
  });

  it("names traversal, broken regexes, unknown repositories, and missing relationships", () => {
    const problems = rulesProblems([{ ...api, paths: ["../secrets", "src/(open"], repositories: ["cm", "mobile"] }], ["cm"]);
    expect(problems).toEqual([
      "api: repository 'mobile' is not configured.",
      "api: '../secrets' points outside the repository.",
      "api: 'src/(open' is not a valid regular expression.",
      "api: related domain 'ui' does not exist.",
    ]);
  });

  it("keeps relationships in step when a domain is renamed or removed", () => {
    expect(renameRule([api, ui], "ui", "screens")[0]?.relationships).toEqual(["screens"]);
    expect(removeRule([api, ui], "ui")).toEqual([{ ...api, relationships: [] }]);
  });

  it("splits lines and creates a unique new domain", () => {
    expect(lines("a, b\n\n  c  \r\n")).toEqual(["a, b", "c"]);
    expect(emptyRule([{ ...ui, key: "domain-2" }], "cm").key).toBe("domain-3");
  });
});
