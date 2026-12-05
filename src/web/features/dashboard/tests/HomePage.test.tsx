import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { HomePage } from "../pages/HomePage";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const at = "2026-01-01T00:00:00Z";
const snapshot = {
  generatedAt: at,
  urgent: [
    { kind: "Alert", alertKind: "Conflict", runId: "r1", workLabel: "One", title: "Clash", detail: "d1", targetId: "a1", revision: 1, since: at },
    { kind: "Decision", alertKind: null, runId: "r2", workLabel: "Two", title: "Choose", detail: "d2", targetId: null, revision: 1, since: at },
  ],
  stages: [
    { stageKey: "analyze", number: 1, name: "Analyze", ownerLabel: "Ada", runs: [{ runId: "r1", workLabel: "One", state: "Running", updatedAt: at }] },
    { stageKey: "design", number: 2, name: "Design", ownerLabel: "Bob", runs: [] },
  ],
  agents: [
    { agentLabel: "Zed", state: "Done", runId: "r1", stageNumber: 2, stageName: "Design", area: "b", summary: null, updatedAt: at },
    { agentLabel: "Amy", state: "Done", runId: "r1", stageNumber: 2, stageName: "Design", area: "a", summary: "ok", updatedAt: at },
    { agentLabel: "Ben", state: "Done", runId: "r1", stageNumber: 2, stageName: "Design", area: null, summary: "ok", updatedAt: at },
    { agentLabel: "Cy", state: "Done", runId: "r1", stageNumber: 1, stageName: "Analyze", area: null, summary: "ok", updatedAt: at },
  ],
  recentlyFinished: [{ runId: "r3", workLabel: "Three", state: "Done", updatedAt: at }],
};

describe("HomePage", () => {
  it("summarises urgent work, stages, agents and finished runs", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json(snapshot))));
    render(<HomePage />);
    expect(await screen.findByText("Clash")).toBeDefined();
    expect(screen.getByText("Conflict between Agents")).toBeDefined();
    expect(screen.getByText("No work here.")).toBeDefined();
    expect(screen.getByText("Recently finished")).toBeDefined();
    const names = screen.getAllByRole("row").map((row) => row.textContent);
    expect(names.findIndex((text) => text.startsWith("Cy"))).toBeLessThan(names.findIndex((text) => text.startsWith("Amy")));
    expect(names.findIndex((text) => text.startsWith("Amy"))).toBeLessThan(names.findIndex((text) => text.startsWith("Zed")));
  });

  it("shows empty states", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json({ ...snapshot, urgent: [], agents: [], recentlyFinished: [] }))));
    render(<HomePage />);
    expect(await screen.findByText(/No alerts, decisions/)).toBeDefined();
    expect(screen.getByText(/No Agent has worked yet/)).toBeDefined();
    expect(screen.queryByText("Recently finished")).toBeNull();
  });

  it("reports an unreachable engine", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(new Response("", { status: 500, statusText: "Boom" }))));
    render(<HomePage />);
    expect(await screen.findByText(/could not be reached/)).toBeDefined();
  });
});
