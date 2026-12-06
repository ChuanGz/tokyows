import { expect, test } from "@playwright/test";
import type { Page } from "@playwright/test";

const library = ["state-transition-testing", "async-behavior-testing", "behavior-parity-testing"];
const stamp = { version: 1, createdAt: "2026-01-01T00:00:00Z", actor: "sam", notes: null };

function sora(skills: string[]) {
  return {
    id: "sora", name: "Sora", roleKey: "verifier", roleTitle: "Verifier", provider: "claude", model: "m1", effort: "low",
    traits: "", style: "", skills, permissionMode: "workspace-run", allowedCommands: [], tools: [], memory: [],
    profileVersion: "v1", tier: null, minTier: null, maxTier: null,
  };
}

async function serveEngine(page: Page, initial: string[]) {
  let saved = initial;
  let version = 1;
  const puts: { agents: { skills: string[] }[] }[] = [];
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (path === "/api/features") return route.fulfill({ json: { project: { key: "ECOM", name: "Commerce System", root: "C:/ECOM", demo: false }, home: false, flow: false, growth: false, office: false, pool: false, team: true, runs: false, knowledge: false, skills: false, work: false, connect: false, settings: false } });
    if (path === "/api/skills") return route.fulfill({ json: library.map((skillId) => ({ skill: { skillId, version: 1 }, usedBy: [] })) });
    if (path === "/api/pool") return route.fulfill({ json: { current: { catalog: { providers: [{ name: "claude", enabled: true, models: ["m1"], efforts: ["low"] }], tiers: [] } }, quotas: [] } });
    if (path === "/api/team" && request.method() === "PUT") {
      const body = request.postDataJSON() as { agents: { skills: string[] }[] };
      puts.push(body);
      saved = body.agents[0]?.skills ?? [];
      version += 1;
      return route.fulfill({ json: { succeeded: true, message: "Saved.", problems: [] } });
    }
    if (path === "/api/team") return route.fulfill({ json: { current: { ...stamp, version, agents: [sora(saved)] }, history: [{ ...stamp, version }], problems: [] } });
    return route.fulfill({ status: 404, json: {} });
  });
  return puts;
}

test.describe("Team skills assignment with a mocked engine API", () => {
  test("pasted filenames are normalized, validated, saved and reloaded while the core stays visible", async ({ page }) => {
    const puts = await serveEngine(page, []);
    await page.goto("/#/team");

    const skills = page.getByLabel("Skills");
    await expect(page.getByLabel("Mandatory core of sora")).toContainText("verifier-core (core-1)");

    await skills.fill("state-transition-testing.md, async-behavior-testing.md; State-Transition-Testing.MD\nmissing-skill.md");
    await expect(page.getByRole("alert")).toContainText("Not in the Skills library: missing-skill.");
    await expect(page.getByRole("button", { name: "Save new version" })).toBeDisabled();

    await skills.fill("state-transition-testing.md, async-behavior-testing.md; State-Transition-Testing.MD");
    await skills.blur();
    await expect(skills).toHaveValue("state-transition-testing, async-behavior-testing");
    await page.getByRole("button", { name: "Save new version" }).click();
    await expect(page.getByText("Saved.")).toBeVisible();
    expect(puts[0]?.agents[0]?.skills).toEqual(["state-transition-testing", "async-behavior-testing"]);

    await page.reload();
    await expect(page.getByLabel("Skills")).toHaveValue("state-transition-testing, async-behavior-testing");
    await expect(page.getByLabel("Mandatory core of sora")).toBeVisible();
  });

  test("removing every custom skill keeps the mandatory core", async ({ page }) => {
    const puts = await serveEngine(page, ["state-transition-testing", "behavior-parity-testing"]);
    await page.goto("/#/team");

    await page.getByLabel("Skills").fill("");
    await page.getByRole("button", { name: "Save new version" }).click();
    await expect(page.getByText("Saved.")).toBeVisible();
    expect(puts[0]?.agents[0]?.skills).toEqual([]);

    await page.reload();
    await expect(page.getByLabel("Skills")).toHaveValue("");
    await expect(page.getByLabel("Mandatory core of sora")).toContainText("always active");
  });
});
