import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { GrowthPage } from "../pages/GrowthPage";

type Handler = (method: string, body: unknown) => unknown;

function serve(routes: Record<string, Handler>) {
  const calls: { path: string; method: string; body: unknown }[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn((input: string, init?: RequestInit) => {
      const method = init?.method ?? "GET";
      const body = typeof init?.body === "string" ? (JSON.parse(init.body) as unknown) : undefined;
      calls.push({ path: input, method, body });
      const handler = routes[input];
      if (!handler) return Promise.resolve(new Response("", { status: 500, statusText: "Broken" }));
      return Promise.resolve(Response.json(handler(method, body)));
    }),
  );
  return calls;
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const limits = { failuresBeforeGuidance: 2, attemptsAfterGuidance: 3, maxReworksPerRun: 4, upstreamAlertThreshold: 5 };
const agent = { id: "ag1", name: "Ada", roleKey: "dev", roleTitle: "Developer", provider: "p", model: "opus", effort: "high", traits: "careful", style: "terse", skills: [], permissionMode: "Default", allowedCommands: [] };
const signal = { key: "s1", kind: "recurring-failure", subject: "Plan review fails", count: 3, runIds: ["r1", "r2"], examples: ["ex one", "ex two"], suggestedTargetKind: "skill", suggestedTargetId: "sk1" };

function proposal(id: string, status: string, extra: object = {}) {
  return {
    id, targetKind: "skill", targetId: "sk1", baseVersion: 2, title: `Title ${id}`, evidence: `Evidence ${id}`, signalKey: null,
    change: { instructions: `Do ${id}` }, rubric: ["clarity", "safety"], status, evaluation: null, approvedBy: null, approvedAt: null,
    predecessorVersion: null, activatedVersion: null, activatedAt: null, rolledBackAt: null, note: null, revision: 7, createdBy: "me",
    createdAt: "2026-12-01T00:00:00Z", adoption: null, ...extra,
  };
}

const evaluation = (verdict: string, risks: string[] = []) => ({
  result: { verdict, beforeScores: [1, 4], afterScores: [3, 2], rationale: `Because ${verdict}`, risks },
  error: null, inputTokens: 1500, outputTokens: 800, evaluatedAt: "2026-12-01T00:00:00Z",
});

const allProposals = [
  proposal("p1", "Draft"),
  proposal("p2", "Evaluating"),
  proposal("p3", "Evaluated", { evaluation: evaluation("better", ["risk a", "risk b"]) }),
  proposal("p4", "EvaluationFailed", { evaluation: { result: null, error: "eval broke", inputTokens: 0, outputTokens: 0, evaluatedAt: "2026-12-01T00:00:00Z" } }),
  proposal("p5", "Approved", { approvedBy: "boss", approvedAt: "2026-12-01T00:00:00Z", evaluation: evaluation("same") }),
  proposal("p6", "Active", { activatedVersion: 3, targetKind: "agent", change: { agent }, evaluation: evaluation("worse"), adoption: { countBefore: 5, countSince: 1, runsSince: 4 } }),
  proposal("p7", "RolledBack", { targetKind: "flow", change: { flow: { key: "f", name: "F", limits } }, approvedBy: "boss", adoption: { countBefore: 1, countSince: 4, runsSince: 4 } }),
  proposal("p8", "Rejected", { adoption: { countBefore: 2, countSince: 2, runsSince: 1 } }),
];

function routes(over: Record<string, Handler> = {}): Record<string, Handler> {
  return {
    "/api/growth/signals": () => [signal],
    "/api/growth/proposals": () => allProposals,
    "/api/skills": () => [{ skill: { skillId: "sk1", version: 2, instructions: "Old text" }, usedBy: [] }],
    "/api/team": () => ({ agents: [], problems: [], history: [], current: { agents: [agent, { ...agent, id: "ag2", name: "", roleTitle: "Tester" }] } }),
    "/api/flow": () => ({ active: { key: "flow1", name: "Flow", limits }, problems: [], revision: 1, history: [] }),
    ...over,
  };
}

describe("GrowthPage", () => {
  it("shows errors from both lists", async () => {
    serve({});
    render(<GrowthPage />);
    expect((await screen.findAllByText(/500 Broken/)).length).toBe(2);
  });

  it("shows empty states", async () => {
    serve(routes({ "/api/growth/signals": () => [], "/api/growth/proposals": () => [] }));
    render(<GrowthPage />);
    expect(await screen.findByText("No proposals yet.")).toBeDefined();
    expect(await screen.findByText(/No recurring failure/)).toBeDefined();
  });

  it("renders signals and every proposal state", async () => {
    serve(routes());
    render(<GrowthPage />);
    expect(await screen.findByText("Plan review fails")).toBeDefined();
    expect(screen.getByText("ex one")).toBeDefined();
    expect(await screen.findByText("Title p1")).toBeDefined();
    expect(screen.getByText(/comparing the versions/)).toBeDefined();
    expect(screen.getByText("eval broke")).toBeDefined();
    expect(screen.getByText("Because better")).toBeDefined();
    expect(screen.getByText("Because worse")).toBeDefined();
    expect(screen.getByText(/Risks: risk a; risk b/)).toBeDefined();
    expect(screen.getAllByText("+2").length).toBeGreaterThan(0);
    expect(screen.getAllByText("-2").length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Approved by boss/).length).toBe(2);
    expect(screen.getByText(/1 since adoption \(4 runs\) vs 5 before/)).toBeDefined();
    expect(screen.getByText(/4 since adoption \(4 runs\) vs 1 before/)).toBeDefined();
    expect(screen.getByText(/2 since adoption \(1 runs\) vs 2 before/)).toBeDefined();
    expect(screen.getByText("Do p1")).toBeDefined();
    expect(screen.getByText(/"roleTitle": "Developer"/, { exact: false })).toBeDefined();
  });

  it.each([
    ["Draft", "Title p1", "Run before/after evaluation", "evaluate"],
    ["Evaluated", "Title p3", "Approve", "approve"],
    ["Draft", "Title p1", "Reject", "reject"],
    ["Approved", "Title p5", "Activate as new version", "activate"],
    ["Active", "Title p6", "Roll back", "rollback"],
  ])("runs the %s action %s", async (_status, title, label, action) => {
    const calls = serve(routes({ [`/api/growth/proposals/${title.replace("Title ", "")}/${action}`]: () => ({ succeeded: true, value: null, message: `Did ${action}`, problems: ["extra"], error: null }) }));
    render(<GrowthPage />);
    const card = (await screen.findByText(title)).closest("article") as HTMLElement;
    fireEvent.click(within(card).getByRole("button", { name: label }));
    expect(await screen.findByText(`Did ${action} extra`)).toBeDefined();
    const call = calls.find((entry) => entry.path.endsWith(`/${action}`));
    expect(call?.body).toMatchObject({ expectedRevision: 7 });
    await waitFor(() => { expect(calls.filter((entry) => entry.path === "/api/growth/proposals").length).toBeGreaterThan(1); });
  });

  it("shows conflict and failure outcomes", async () => {
    let error = "Conflict";
    serve(routes({ "/api/growth/proposals/p1/evaluate": () => ({ succeeded: false, value: null, message: "Stale", problems: [], error }) }));
    render(<GrowthPage />);
    const card = (await screen.findByText("Title p1")).closest("article") as HTMLElement;
    fireEvent.click(within(card).getByRole("button", { name: "Run before/after evaluation" }));
    expect(await screen.findByText("Stale")).toBeDefined();
    error = "Invalid";
    fireEvent.click(within(card).getByRole("button", { name: "Run before/after evaluation" }));
    await waitFor(() => { expect(screen.getByText("Stale")).toBeDefined(); });
  });

  it("drafts a skill proposal from a signal", async () => {
    const calls = serve(routes({ "/api/growth/proposals": (method) => (method === "POST" ? { succeeded: true, value: null, message: "Drafted it", problems: [], error: null } : allProposals) }));
    render(<GrowthPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Draft a fix" }));
    expect((screen.getByLabelText<HTMLTextAreaElement>(/Evidence/)).value).toContain("Plan review fails (3 events in runs r1, r2).");
    const instructions = await screen.findByLabelText<HTMLTextAreaElement>("New instructions");
    expect(instructions.value).toBe("Old text");
    fireEvent.change(instructions, { target: { value: "New text" } });
    const submit = screen.getByRole("button", { name: "Draft proposal" });
    expect((submit as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "Fix it" } });
    fireEvent.change(screen.getByLabelText(/Evidence/), { target: { value: "Because" } });
    fireEvent.click(submit);
    expect(await screen.findByText("Drafted it")).toBeDefined();
    expect(screen.queryByText("New proposal", { selector: "h2" })).toBeNull();
    const post = calls.find((call) => call.method === "POST");
    expect(post?.body).toMatchObject({ targetKind: "skill", targetId: "sk1", title: "Fix it", signalKey: "s1", change: { instructions: "New text" } });
  });

  it("shows problems when drafting fails, and can be cancelled", async () => {
    serve(routes({ "/api/growth/proposals": (method) => (method === "POST" ? { succeeded: false, value: null, message: "Refused", problems: ["bad title"], error: "Invalid" } : []) }));
    render(<GrowthPage />);
    fireEvent.click(await screen.findByRole("button", { name: "New proposal" }));
    const picker = await screen.findByLabelText("Skill");
    await screen.findByRole("option", { name: "sk1 (v2)" });
    fireEvent.change(picker, { target: { value: "sk1" } });
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "T" } });
    fireEvent.change(screen.getByLabelText(/Evidence/), { target: { value: "E" } });
    fireEvent.click(screen.getByRole("button", { name: "Draft proposal" }));
    expect(await screen.findByText("Refused")).toBeDefined();
    expect(screen.getByText("bad title")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Cancel" }));
    expect(screen.queryByLabelText("Title")).toBeNull();
  });

  it("edits an agent proposal", async () => {
    const calls = serve(routes({ "/api/growth/proposals": (method) => (method === "POST" ? { succeeded: true, value: null, message: "Agent drafted", problems: [], error: null } : []) }));
    render(<GrowthPage />);
    fireEvent.click(await screen.findByRole("button", { name: "New proposal" }));
    fireEvent.change(screen.getByLabelText("Target"), { target: { value: "agent" } });
    const picker = screen.getByLabelText("Agent");
    await screen.findByRole("option", { name: "Tester" });
    expect(screen.getByRole("option", { name: "Ada · Developer" })).toBeDefined();
    fireEvent.change(picker, { target: { value: "ag1" } });
    fireEvent.change(await screen.findByLabelText("Traits"), { target: { value: "bold" } });
    fireEvent.change(screen.getByLabelText("Model"), { target: { value: "sonnet" } });
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "A" } });
    fireEvent.change(screen.getByLabelText(/Evidence/), { target: { value: "E" } });
    fireEvent.click(screen.getByRole("button", { name: "Draft proposal" }));
    expect(await screen.findByText("Agent drafted")).toBeDefined();
    expect(calls.find((call) => call.method === "POST")?.body).toMatchObject({ targetKind: "agent", targetId: "ag1", change: { agent: { traits: "bold", model: "sonnet" } } });
    fireEvent.click(screen.getByRole("button", { name: "New proposal" }));
    fireEvent.change(screen.getByLabelText("Target"), { target: { value: "agent" } });
    fireEvent.change(screen.getByLabelText("Agent"), { target: { value: "ag2" } });
    fireEvent.change(screen.getByLabelText("Agent"), { target: { value: "" } });
    expect(screen.queryByLabelText("Traits")).toBeNull();
  });

  it("edits flow limits", async () => {
    const calls = serve(routes({ "/api/growth/proposals": (method) => (method === "POST" ? { succeeded: true, value: null, message: "Flow drafted", problems: [], error: null } : []) }));
    render(<GrowthPage />);
    fireEvent.click(await screen.findByRole("button", { name: "New proposal" }));
    fireEvent.change(screen.getByLabelText("Target"), { target: { value: "flow" } });
    expect(await screen.findByText("Active flow: flow1")).toBeDefined();
    fireEvent.change(await screen.findByLabelText(/Attempts after guidance/i), { target: { value: "9" } });
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "F" } });
    fireEvent.change(screen.getByLabelText(/Evidence/), { target: { value: "E" } });
    fireEvent.click(screen.getByRole("button", { name: "Draft proposal" }));
    expect(await screen.findByText("Flow drafted")).toBeDefined();
    expect(calls.find((call) => call.method === "POST")?.body).toMatchObject({ targetKind: "flow", targetId: "flow1", change: { flow: { limits: { attemptsAfterGuidance: 9 } } } });
  });
});
