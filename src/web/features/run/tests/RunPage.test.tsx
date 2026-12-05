import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { RunPage } from "../pages/RunPage";

const detail = (patch: Record<string, unknown> = {}) => ({
  run: {
    id: "r1", revision: 1, state: "Running", stateReason: "Waiting on build", workLabel: "Ship feature", startedBy: "sam", createdAt: "2026-01-01T00:00:00Z",
    repositoryKey: "repo", flowVersion: 2, teamVersion: 3, workspacePath: "C:/ws", stageKey: "analyze", workItem: { url: "http://x/1", reference: { source: "jira", key: "A-1" } },
  },
  decisions: [], gates: [], alerts: [], attempts: [], findings: [], handoffs: [], questions: [], lessons: [], guidance: [{ id: "g", requestType: "Ideas", status: "Pending", trace: [], reply: null, proposal: null, diagnosis: null, goal: "Goal", purpose: "p", question: "q" }],
  ...patch,
});

function route(handlers: Record<string, () => Response>) {
  vi.stubGlobal("fetch", vi.fn((url: string) => {
    const match = Object.entries({ "/api/flow": () => Response.json({ active: { stages: [] } }), ...handlers }).find(([prefix]) => url.startsWith(prefix));
    return Promise.resolve(match ? match[1]() : Response.json([]));
  }));
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("RunPage", () => {
  it("shows the header, progress and opens the workspace", async () => {
    route({
      "/api/runs/r1/open-workspace": () => Response.json({ launched: true }),
      "/api/runs/r1": () => Response.json(detail()),
      "/api/flow": () => Response.json({ active: { stages: [{ key: "analyze", name: "Analyze", number: 1, gateAfter: false }] } }),
    });
    render(<RunPage runId="r1" />);
    expect(await screen.findByText("Ship feature")).toBeDefined();
    expect(screen.getByText("Waiting on build")).toBeDefined();
    expect(await screen.findByLabelText("Stages")).toBeDefined();
    expect(screen.getByRole("tab", { name: "Team Lead (1)" })).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Open in VS Code" }));
    expect(await screen.findByText("Opened workspace in vscode.")).toBeDefined();
  });

  it("reports workspace failures", async () => {
    let launched: Response = Response.json({ launched: false, error: "No code" });
    route({
      "/api/runs/r1/open-workspace": () => launched,
      "/api/runs/r1": () => Response.json(detail()),
    });
    render(<RunPage runId="r1" />);
    fireEvent.click(await screen.findByRole("button", { name: "Open folder" }));
    expect(await screen.findByText("No code")).toBeDefined();
    launched = new Response("", { status: 500, statusText: "Boom" });
    fireEvent.click(screen.getByRole("button", { name: "Open folder" }));
    expect(await screen.findByText(/500 Boom/)).toBeDefined();
  });

  it("switches between every tab", async () => {
    route({ "/api/runs/r1/usage": () => Response.json({ total: { calls: 0 }, byAgent: [], byStage: [] }), "/api/runs/r1/": () => Response.json([]), "/api/runs/r1": () => Response.json(detail({ run: { ...detail().run, workspacePath: null, workItem: { url: null, reference: { source: "jira", key: "A-1" } } } })) });
    render(<RunPage runId="r1" />);
    await screen.findByText("Ship feature");
    for (const [tab, text] of [
      ["Reports (A/D)", /No Analyze/], ["Work", "No attempts yet."], ["Handoffs", "No handoffs yet."], ["Team Lead (1)", "Goal"], ["Lessons", /not taught the team a lesson/],
      ["Operator stand-in", /./], ["Evidence", "No evidence yet."], ["Usage", "No model calls yet."], ["Timeline", "No history yet."],
    ] as const) {
      fireEvent.click(screen.getByRole("tab", { name: tab }));
      if (tab !== "Operator stand-in") expect((await screen.findAllByText(text)).length).toBeGreaterThan(0);
    }
  });

  it("lists the lessons a run taught the team", async () => {
    const lesson = {
      id: "l1", runId: "r1", workLabel: "A-1: Ship feature", stageKey: "analyze", kind: "decision", situation: "How should a percentage be rounded?",
      lesson: "Round down", reason: "100% must mean done.", sourceId: "d1", recordedBy: "Operator", createdAt: "2026-01-01T00:00:00Z",
    };
    route({ "/api/runs/r1": () => Response.json(detail({ lessons: [lesson] })) });
    render(<RunPage runId="r1" />);
    fireEvent.click(await screen.findByRole("tab", { name: "Lessons (1)" }));
    expect(await screen.findByText("Round down")).toBeDefined();
    expect(screen.getByText("Operator decision")).toBeDefined();
    expect(screen.getByText("Situation: How should a percentage be rounded?")).toBeDefined();
    expect(screen.queryByRole("link", { name: "A-1: Ship feature" })).toBeNull();
  });

  it("explains a run that cannot be loaded", async () => {
    route({ "/api/runs/r1": () => new Response("", { status: 404, statusText: "Missing" }) });
    render(<RunPage runId="r1" />);
    expect(await screen.findByText(/could not be loaded/)).toBeDefined();
  });
});
