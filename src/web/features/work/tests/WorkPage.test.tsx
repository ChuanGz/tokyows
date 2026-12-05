import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { WorkPage } from "../pages/WorkPage";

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
      if (!handler) return Promise.resolve(new Response("", { status: 404, statusText: "Missing" }));
      return Promise.resolve(Response.json(handler(method, body)));
    }),
  );
  return calls;
}

const sprint = { source: "jira", id: "7", name: "Sprint 7", state: "active", start: "2026-12-01", end: "2026-12-05" };
const issue = (key: string, extra: object = {}) => ({ reference: { source: "jira", key }, title: `Title ${key}`, status: "Open", assignee: null, issueType: null, blockedBy: [], ...extra });
const entry = (issueKey: string, extra: object = {}) => ({ issueKey, assignee: null, start: null, end: null, dependsOn: [], note: null, ...extra });
const record = (issueKey: string, extra: object = {}) => ({ id: `r-${issueKey}`, source: "jira", issueKey, model: "opus", effort: "high", state: "Completed", verdict: "ready", report: null, research: null, error: null, durationMs: null, createdAt: "2026-12-01T00:00:00Z", ...extra });

function makeBoard(over: object = {}) {
  return {
    sprint,
    issues: [issue("A-1", { assignee: "ann", issueType: "Story" }), issue("A-2", { blockedBy: ["A-1"] }), issue("A-3"), issue("A-4")],
    refinements: [
      record("A-1", { durationMs: 2000, research: { provenance: "searched", sources: ["wiki", "docs"], reason: null } }),
      record("A-2", { state: "Failed", verdict: null, error: "boom", research: { provenance: "none", sources: [], reason: null } }),
      record("A-3", {
        verdict: "needs-work",
        research: { provenance: "none", sources: [], reason: "offline" },
        report: {
          verdict: "needs-work",
          summary: "Needs detail",
          findings: [
            { category: "scope", severity: "high", text: "too big" },
            { category: "tests", severity: "medium", text: "no tests" },
            { category: "docs", severity: "low", text: "no docs" },
          ],
          questionsForPo: ["Why?"],
          suggestedCriteria: ["Do X"],
        },
      }),
    ],
    plan: { sprintKey: "jira:7", revision: 3, updatedAt: null, actor: null, entries: [entry("A-1", { assignee: "ann", start: "2026-12-02", end: "2026-12-03" })] },
    startOrder: ["A-1"],
    warnings: [
      { issueKey: "A-1", kind: "stale", message: "Stale A-1" },
      { issueKey: "A-2", kind: "blocked", message: "Blocked A-2" },
    ],
    ...over,
  };
}

const sprintsView = { sprints: [sprint, { ...sprint, source: "ado", id: "9", name: "Sprint 9" }], unavailable: ["ado is offline"] };

function baseRoutes(board: () => unknown = makeBoard, extra: Record<string, Handler> = {}): Record<string, Handler> {
  return {
    "/api/work/sprints": () => sprintsView,
    "/api/work/sprints/jira%3A7": () => ({ succeeded: true, value: board() }),
    "/api/work/sprints/ado%3A9": () => ({ succeeded: true, value: makeBoard({ sprint: { ...sprint, source: "ado", id: "9", name: "Sprint 9" }, issues: [], plan: { sprintKey: "ado:9", revision: 1, updatedAt: null, actor: null, entries: [] }, refinements: [], warnings: [] }) }),
    "/api/runs": () => [{ id: "run1", state: "Running", workItem: { reference: { source: "jira", key: "A-3" } } }],
    ...extra,
  };
}

beforeEach(() => {
  window.location.hash = "";
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("WorkPage", () => {
  it("shows loading then an error when sprints fail", async () => {
    serve({});
    render(<WorkPage />);
    expect(screen.getByText("Loading…")).toBeDefined();
    expect(await screen.findByText(/404 Missing/)).toBeDefined();
  });

  it("shows an empty state when there are no sprints", async () => {
    serve({ "/api/work/sprints": () => ({ sprints: [], unavailable: [] }) });
    render(<WorkPage />);
    expect(await screen.findByText(/No active or upcoming sprint/)).toBeDefined();
  });

  it("reports a board load failure", async () => {
    serve({ "/api/work/sprints": () => sprintsView, "/api/runs": () => [] });
    render(<WorkPage />);
    expect(await screen.findByText(/404 Missing for \/api\/work\/sprints\/jira%3A7/)).toBeDefined();
  });

  it("renders the board, notices, and switches sprint", async () => {
    serve(baseRoutes());
    render(<WorkPage />);
    expect(await screen.findByText("Not available: ado is offline")).toBeDefined();
    expect(await screen.findByText("Refinement · Sprint 7")).toBeDefined();
    expect(screen.getByText("Title A-1", { exact: false })).toBeDefined();
    expect(screen.getByText(/blocked by A-1/)).toBeDefined();
    expect(screen.getByText("Story")).toBeDefined();
    expect(screen.getByText("Running").getAttribute("href")).toBe("#/runs/run1");
    expect(screen.getAllByText("Not refined").length).toBe(1);
    expect(screen.getByText("Stale A-1")).toBeDefined();
    expect(screen.getByText("Blocked A-2")).toBeDefined();
    fireEvent.change(screen.getByLabelText("Sprint"), { target: { value: "ado:9" } });
    expect(await screen.findByText("Refinement · Sprint 9")).toBeDefined();
  });

  it("opens and closes refinement details", async () => {
    serve(baseRoutes());
    render(<WorkPage />);
    await screen.findByText("Refinement · Sprint 7");
    fireEvent.click(screen.getByText("needs-work"));
    expect(screen.getByText("Needs detail")).toBeDefined();
    expect(screen.getByText(/none \(offline\)/)).toBeDefined();
    expect(screen.getByText("Why?")).toBeDefined();
    expect(screen.getByText("Do X")).toBeDefined();
    expect(screen.getByText("scope")).toBeDefined();
    fireEvent.click(screen.getByText("Close"));
    expect(screen.queryByText("Needs detail")).toBeNull();

    fireEvent.click(screen.getByText("Failed"));
    expect(screen.getByText("boom")).toBeDefined();
    expect(screen.getByText(/none \(no source\)/)).toBeDefined();
    fireEvent.click(screen.getAllByText("Failed")[0] as HTMLElement);
    expect(screen.queryByText("boom")).toBeNull();

    fireEvent.click(screen.getAllByText("ready")[0] as HTMLElement);
    expect(screen.getByText(/used wiki; docs/)).toBeDefined();
  });

  it("refines the selected tickets and reports success", async () => {
    const calls = serve(baseRoutes(makeBoard, { "/api/work/refinements": () => ({ succeeded: true, value: [], message: "Refined", problems: ["one note"], error: null }) }));
    render(<WorkPage />);
    await screen.findByText("Refinement · Sprint 7");
    const button = screen.getByRole("button", { name: /Refine\s+selected/ });
    expect((button as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(screen.getByLabelText("Select A-4"));
    fireEvent.change(screen.getByLabelText("Model override"), { target: { value: "sonnet" } });
    fireEvent.click(screen.getByLabelText("Select A-3"));
    fireEvent.click(screen.getByLabelText("Select A-3"));
    fireEvent.click(screen.getByRole("button", { name: /Refine 1 selected/ }));
    expect(await screen.findByText("Refined one note")).toBeDefined();
    const refine = calls.find((call) => call.path === "/api/work/refinements");
    expect(refine?.body).toMatchObject({ source: "jira", issueKeys: ["A-4"], model: "sonnet" });
    await waitFor(() => { expect(screen.getByLabelText<HTMLInputElement>("Select A-4").checked).toBe(false); });
  });

  it("reports a refinement failure and keeps the selection", async () => {
    serve(baseRoutes(makeBoard, { "/api/work/refinements": () => ({ succeeded: false, value: null, message: "Nope", problems: ["bad"], error: "Failed" }) }));
    render(<WorkPage />);
    await screen.findByText("Refinement · Sprint 7");
    fireEvent.click(screen.getByLabelText("Select A-4"));
    fireEvent.click(screen.getByRole("button", { name: /Refine 1 selected/ }));
    expect(await screen.findByText("Nope bad")).toBeDefined();
    expect(screen.getByLabelText<HTMLInputElement>("Select A-4").checked).toBe(true);
  });

  it("starts a run and navigates, or reports failure", async () => {
    let succeed = true;
    const calls = serve(baseRoutes(makeBoard, { "/api/runs": (method) => (method === "POST" ? { succeeded: succeed, runId: succeed ? "run9" : null, message: succeed ? "Started" : "Cannot start" } : []) }));
    render(<WorkPage />);
    await screen.findByText("Refinement · Sprint 7");
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    expect(await screen.findByText("Started")).toBeDefined();
    expect(window.location.hash).toBe("#/runs/run9");
    expect(calls.some((call) => call.method === "POST" && call.path === "/api/runs")).toBe(true);
    succeed = false;
    fireEvent.click(screen.getByRole("button", { name: "Start next: A-1" }));
    expect(await screen.findByText("Cannot start")).toBeDefined();
  });

  describe("drop plan editor", () => {
    async function ready() {
      render(<WorkPage />);
      await screen.findByText("Drop Plan · revision 3");
    }

    async function flush(ms: number) {
      await act(async () => {
        await vi.advanceTimersByTimeAsync(ms);
      });
    }

    it("adds an unplanned ticket, edits it, and autosaves", async () => {
      let revision = 3;
      const calls = serve(baseRoutes(makeBoard, { "/api/work/drop-plans/jira%3A7": (_m, body) => { revision += 1; return { succeeded: true, value: { sprintKey: "jira:7", revision, updatedAt: null, actor: null, entries: (body as { entries: unknown[] }).entries }, message: "ok", problems: [], error: null }; } }));
      await ready();
      fireEvent.click(screen.getByRole("button", { name: "+ A-2" }));
      expect(screen.getByLabelText("A-2 depends on")).toBeDefined();
      expect(screen.getByLabelText<HTMLInputElement>("A-2 depends on").value).toBe("A-1");
      fireEvent.change(screen.getByLabelText("A-2 start"), { target: { value: "2026-12-03" } });
      fireEvent.change(screen.getByLabelText("A-2 end"), { target: { value: "2026-12-04" } });
      fireEvent.change(screen.getByLabelText("A-2 assignee"), { target: { value: "bob" } });
      fireEvent.change(screen.getByLabelText("A-2 depends on"), { target: { value: "A-1" } });
      fireEvent.change(screen.getByLabelText("A-1 start"), { target: { value: "" } });
      fireEvent.change(screen.getByLabelText("A-1 start"), { target: { value: "2026-12-01" } });
      fireEvent.change(screen.getByLabelText("A-1 end"), { target: { value: "" } });
      fireEvent.change(screen.getByLabelText("A-1 end"), { target: { value: "2026-12-02" } });
      fireEvent.change(screen.getByLabelText("A-1 assignee"), { target: { value: "" } });
      vi.useFakeTimers();
      fireEvent.change(screen.getByLabelText("A-1 assignee"), { target: { value: "cy" } });
      await flush(1300);
      vi.useRealTimers();
      expect(await screen.findByText("Saved revision 4.")).toBeDefined();
      const saved = calls.find((call) => call.method === "PUT");
      expect(saved?.body).toMatchObject({ expectedRevision: 3 });
      expect((saved?.body as { entries: unknown[] }).entries.length).toBe(2);
    });

    it("removes an entry and shows a blocking problem without saving", async () => {
      const calls = serve(baseRoutes(() => makeBoard({ plan: { sprintKey: "jira:7", revision: 3, updatedAt: null, actor: null, entries: [entry("A-1"), entry("A-2", { dependsOn: ["A-1"] })] } })));
      await ready();
      fireEvent.change(screen.getByLabelText("A-2 depends on"), { target: { value: "A-1, A-9" } });
      expect(await screen.findByText(/A-2 depends on A-9, which is not planned\. Not saved until fixed\./)).toBeDefined();
      vi.useFakeTimers();
      await flush(3000);
      vi.useRealTimers();
      expect(calls.some((call) => call.method === "PUT")).toBe(false);
      fireEvent.click(screen.getByRole("button", { name: "Remove A-2" }));
      expect(screen.queryByLabelText("A-2 assignee")).toBeNull();
      expect(screen.getByRole("button", { name: "+ A-2" })).toBeDefined();
    });

    it("handles a save conflict and reloads the latest plan", async () => {
      serve(baseRoutes(makeBoard, { "/api/work/drop-plans/jira%3A7": () => ({ succeeded: false, value: null, message: "Plan changed", problems: [], error: "Conflict" }) }));
      await ready();
      vi.useFakeTimers();
      fireEvent.click(screen.getByRole("button", { name: "+ A-3" }));
      await flush(1300);
      vi.useRealTimers();
      expect(await screen.findByText("Plan changed")).toBeDefined();
      fireEvent.click(screen.getByRole("button", { name: "Reload the latest plan" }));
      await waitFor(() => { expect(screen.queryByText("Plan changed")).toBeNull(); });
      expect(screen.queryByLabelText("A-3 assignee")).toBeNull();
      expect(screen.queryByRole("button", { name: "Reload the latest plan" })).toBeNull();
    });

    it("shows a failed save with its problems", async () => {
      serve(baseRoutes(makeBoard, { "/api/work/drop-plans/jira%3A7": () => ({ succeeded: false, value: null, message: "Rejected", problems: ["why"], error: "Invalid" }) }));
      await ready();
      vi.useFakeTimers();
      fireEvent.click(screen.getByRole("button", { name: "+ A-4" }));
      await flush(1300);
      vi.useRealTimers();
      expect(await screen.findByText("Rejected why")).toBeDefined();
    });

    it("adopts a newer plan from the server when nothing is pending", async () => {
      let revision = 3;
      serve(baseRoutes(() => makeBoard({ plan: { sprintKey: "jira:7", revision, updatedAt: null, actor: null, entries: [entry("A-1")] } })));
      vi.useFakeTimers({ shouldAdvanceTime: true });
      await ready();
      revision = 5;
      await flush(5000);
      vi.useRealTimers();
      expect(await screen.findByText("Drop Plan · revision 5")).toBeDefined();
    });

    it("flags cycles and omits the start button when nothing is ready", async () => {
      serve(baseRoutes(() => makeBoard({ refinements: [], plan: { sprintKey: "jira:7", revision: 3, updatedAt: null, actor: null, entries: [entry("A-1", { dependsOn: ["A-2"] }), entry("A-2", { dependsOn: ["A-1"] })] } })));
      await ready();
      expect(screen.getByText(/The dependencies form a cycle/)).toBeDefined();
      expect(screen.queryByText(/Start next/)).toBeNull();
    });
  });
});
