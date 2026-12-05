import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { TeamPage } from "../pages/TeamPage";

const agent = (id: string, patch = {}) => ({
  id, name: id, roleKey: id, roleTitle: "Dev", provider: "claude", model: "m1", effort: "low", traits: "t", style: "s", skills: ["a"],
  permissionMode: "read-only", allowedCommands: ["ls"], tools: ["x"], memory: ["m.md"], profileVersion: "v1", tier: null, minTier: null, maxTier: null, ...patch,
});
const version = { version: 1, createdAt: "2026-01-01T00:00:00Z", actor: "sam", notes: null };
const team = { current: { ...version, agents: [agent("ada"), agent("team-lead", { name: "" })] }, history: [version, { ...version, version: 0, notes: "first" }], problems: [{ subject: "ada", message: "odd" }] };
const providers = [
  { name: "claude", enabled: true, models: ["m1", "m2"], efforts: ["low", "high"] },
  { name: "codex", enabled: true, models: ["c1"], efforts: ["mid"] },
  { name: "off", enabled: false, models: [], efforts: [] },
];
const pool = { current: { catalog: { providers, tiers: [] } }, quotas: [] };

function serve(save: Response = Response.json({ succeeded: true, message: "Saved.", problems: [] }), withPool = true) {
  const calls: Record<string, unknown>[] = [];
  vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === "PUT") {
      calls.push(JSON.parse(init.body as string) as Record<string, unknown>);
      return Promise.resolve(save.clone());
    }
    if (url === "/api/skills") return Promise.resolve(Response.json(["a", "b", "async-behavior-testing", "state-transition-testing"].map((skillId) => ({ skill: { skillId, version: 1 }, usedBy: [] }))));
    if (url === "/api/pool") return Promise.resolve(withPool ? Response.json(pool) : new Response("", { status: 500, statusText: "Boom" }));
    return Promise.resolve(Response.json(team));
  }));
  return calls;
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("TeamPage", () => {
  it("normalizes pasted skill filenames, flags unknown ones and shows the verifier core", async () => {
    const calls = serve();
    vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
      if (init?.method === "PUT") {
        calls.push(JSON.parse(init.body as string) as Record<string, unknown>);
        return Promise.resolve(Response.json({ succeeded: true, message: "Saved.", problems: [] }));
      }
      if (url === "/api/skills") return Promise.resolve(Response.json(["a", "async-behavior-testing", "state-transition-testing"].map((skillId) => ({ skill: { skillId, version: 1 }, usedBy: [] }))));
      if (url === "/api/pool") return Promise.resolve(Response.json(pool));
      return Promise.resolve(Response.json({ ...team, current: { ...team.current, agents: [agent("verifier", { skills: [] })] }, problems: [] }));
    }));
    render(<TeamPage />);
    const field = await screen.findByLabelText("Skills");
    expect(screen.getByLabelText("Mandatory core of verifier").textContent).toContain("verifier-core (core-1)");
    fireEvent.change(field, { target: { value: "state-transition-testing.md, async-behavior-testing.md;\nState-Transition-Testing.MD  missing-one.md" } });
    expect(await screen.findByText(/Not in the Skills library: missing-one\./)).toBeDefined();
    expect(screen.getByRole<HTMLButtonElement>("button", { name: "Save new version" }).disabled).toBe(true);
    fireEvent.change(field, { target: { value: "state-transition-testing.md, async-behavior-testing.md ; STATE-TRANSITION-TESTING" } });
    fireEvent.blur(field);
    expect((field as HTMLInputElement).value).toBe("state-transition-testing, async-behavior-testing");
    expect(screen.queryByRole("alert")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    await waitFor(() => { expect(calls).toHaveLength(1); });
    expect((calls[0] as { agents: { skills: string[] }[] }).agents[0]?.skills).toEqual(["state-transition-testing", "async-behavior-testing"]);
  });

  it("shows the saved team, its versions and engine problems", async () => {
    serve();
    render(<TeamPage />);
    expect(await screen.findByText("Agents")).toBeDefined();
    expect(screen.getByText("ada: odd")).toBeDefined();
    expect(screen.getByText("first")).toBeDefined();
    expect(screen.getByRole<HTMLButtonElement>("button", { name: "Save new version" }).disabled).toBe(true);
  });

  it("edits every kind of field, discards and saves", async () => {
    const calls = serve();
    render(<TeamPage />);
    const name = await screen.findByLabelText("Name of ada");
    fireEvent.change(name, { target: { value: "Ada L" } });
    expect(await screen.findByText("1 changed")).toBeDefined();
    fireEvent.change(screen.getByLabelText("Role title of ada"), { target: { value: "Lead dev" } });
    const card = screen.getByLabelText("Name of ada").closest(".card") as HTMLElement;
    const selects = within(card).getAllByRole("combobox");
    fireEvent.change(selects[0] as HTMLElement, { target: { value: "codex" } });
    fireEvent.change(selects[0] as HTMLElement, { target: { value: "claude" } });
    fireEvent.change(selects[1] as HTMLElement, { target: { value: "m2" } });
    fireEvent.change(selects[2] as HTMLElement, { target: { value: "high" } });
    fireEvent.change(selects[3] as HTMLElement, { target: { value: "workspace-write" } });
    fireEvent.change(screen.getByLabelText("tier of ada"), { target: { value: "T2" } });
    fireEvent.change(screen.getByLabelText("minTier of ada"), { target: { value: "T1" } });
    fireEvent.change(screen.getByLabelText("maxTier of ada"), { target: { value: "T3" } });
    fireEvent.change(within(card).getByDisplayValue("a"), { target: { value: "a, b" } });
    fireEvent.change(within(card).getByDisplayValue("t"), { target: { value: "bold" } });
    fireEvent.change(within(card).getByDisplayValue("s"), { target: { value: "calm" } });
    fireEvent.change(within(card).getByDisplayValue("ls"), { target: { value: "ls\n git status \n" } });
    fireEvent.change(within(card).getByDisplayValue("x"), { target: { value: "x, y" } });
    fireEvent.change(within(card).getByDisplayValue("m.md"), { target: { value: "m.md, n.md" } });
    fireEvent.change(screen.getByLabelText("Version notes"), { target: { value: "why" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Saved.")).toBeDefined();
    const sent = calls[0] as { notes: string; expectedVersion: number; agents: Record<string, unknown>[] };
    expect(sent).toMatchObject({ notes: "why", expectedVersion: 1 });
    expect(sent.agents[0]).toMatchObject({ name: "Ada L", roleTitle: "Lead dev", model: "m2", effort: "high", permissionMode: "workspace-write", tier: "T2", maxTier: "T3", skills: ["a", "b"], allowedCommands: ["ls", "git status"] });
  });

  it("discards edits", async () => {
    serve();
    render(<TeamPage />);
    fireEvent.change(await screen.findByLabelText("Name of ada"), { target: { value: "Zed" } });
    fireEvent.click(screen.getByRole("button", { name: "Discard" }));
    await waitFor(() => { expect(screen.getByLabelText<HTMLInputElement>("Name of ada").value).toBe("ada"); });
    fireEvent.change(screen.getByLabelText("tier of ada"), { target: { value: "" } });
  });

  it("blocks saving while the draft has problems", async () => {
    serve();
    render(<TeamPage />);
    fireEvent.change(await screen.findByLabelText("Name of ada"), { target: { value: "" } });
    expect(await screen.findByText(/a name is required/)).toBeDefined();
    expect(screen.getByRole<HTMLButtonElement>("button", { name: "Save new version" }).disabled).toBe(true);
  });

  it("reports a conflict with problems", async () => {
    serve(Response.json({ succeeded: false, error: "Conflict", message: "Stale.", problems: ["p1"] }));
    render(<TeamPage />);
    fireEvent.change(await screen.findByLabelText("Name of ada"), { target: { value: "Zed" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Stale.")).toBeDefined();
    expect(screen.getByText("p1")).toBeDefined();
  });

  it("still renders without the pool and reports a failed team load", async () => {
    serve(undefined, false);
    render(<TeamPage />);
    expect(await screen.findByText("Agents")).toBeDefined();
    cleanup();
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(new Response("", { status: 500, statusText: "Boom" }))));
    render(<TeamPage />);
    expect(await screen.findByText(/500 Boom/)).toBeDefined();
  });
});
