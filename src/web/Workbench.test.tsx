import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";

function responses(...items: object[]) {
  const fetch = vi.fn<typeof globalThis.fetch>();
  for (const item of items) fetch.mockResolvedValueOnce(Response.json(item));
  vi.stubGlobal("fetch", fetch);
  return fetch;
}

function flags(enabled: Record<string, boolean>) {
  return { workflowPlayground: false, ...enabled };
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("Workbench views", () => {
  it("opens the selected persisted timeline from Home", async () => {
    const run = { id: "run-1", title: "Earlier work", project: "Sample project", updatedAt: "2026-12-05T10:00:00Z", state: "passed" };
    const requests = responses(flags({ home: true, runHistory: true }), {
      total: 1, waiting: 0, completed: 1, needsAttention: 0, recent: [run],
    }, [{
      ...run,
      report: { state: "passed", steps: [], gate: null },
      timeline: [{ sequence: 1, label: "Verification", detail: "Recorded evidence", attemptId: "attempt-1" }],
    }]);
    render(<App />);

    fireEvent.click(await screen.findByRole("button", { name: "View run" }));
    expect(await screen.findByText("Recorded evidence")).toBeDefined();
    expect(requests.mock.calls.map(([path]) => path)).toEqual(["/api/features", "/api/home", "/api/history/runs"]);
  });

  it("edits feedback using the active flow revision", async () => {
    const plan = { key: "plan", label: "Plan", approvalAfter: true };
    const current = { revision: 1, feedback: true, steps: [plan] };
    const updated = { revision: 2, feedback: false, steps: [plan] };
    const requests = responses(flags({ flow: true }), current, updated, updated);
    render(<App />);

    fireEvent.click(await screen.findByRole("button", { name: "Skip feedback for new runs" }));
    expect(await screen.findByRole("button", { name: "Include feedback for new runs" })).toBeDefined();
    expect(screen.getByText("Operator approval required before continuing")).toBeDefined();
    expect(requests.mock.calls[2]?.[1]?.body).toBe('{"revision":1,"feedback":false}');
  });

  it("assigns the backup seat and shows the saved roster", async () => {
    const current = { revision: 1, seats: [{ key: "plan", role: "Plan", assignment: "primary" }] };
    const updated = { revision: 2, seats: [{ key: "plan", role: "Plan", assignment: "backup" }] };
    const requests = responses(flags({ team: true }), current, updated, updated);
    render(<App />);

    fireEvent.click(await screen.findByRole("button", { name: "Switch Plan seat" }));
    expect(await screen.findByText("Backup seat")).toBeDefined();
    expect(requests.mock.calls[2]?.[1]?.body).toBe('{"revision":1,"assignment":"backup"}');
  });

  it("shows the backup route after taking the primary offline", async () => {
    const primary = { key: "primary", label: "Primary replay", available: true };
    const backup = { key: "backup", label: "Backup replay", available: true };
    const current = { revision: 1, selected: "primary", candidates: [primary, backup] };
    const updated = { revision: 2, selected: "backup", candidates: [{ ...primary, available: false }, backup] };
    responses(flags({ pool: true }), current, updated, updated);
    render(<App />);

    fireEvent.click(await screen.findByRole("button", { name: "Toggle Primary replay" }));
    expect(await screen.findByText("Next route: Backup replay")).toBeDefined();
  });

  it("keeps station status available when WebGL is unavailable", async () => {
    vi.stubGlobal("WebGL2RenderingContext", undefined);
    responses(flags({ office: true }), {
      stations: [{ key: "plan", role: "Plan", assignment: "backup", state: "waiting", work: "Sample work" }],
    });
    render(<App />);

    expect(await screen.findByText("Waiting for approval")).toBeDefined();
    expect(await screen.findByText("The 3D view is unavailable. Workstation status is listed beside it.")).toBeDefined();
    expect(screen.getByRole("button", { name: /Plan · backup/ })).toBeDefined();
  });

  it("submits a proposal tied to recorded evidence and saves its review", async () => {
    const source = { runId: "run-1", attemptId: "attempt-1", title: "Sample work", evidence: "Two rows were missing." };
    const proposal = { id: "proposal-1", source, change: "Keep finished rows visible.", accepted: null };
    const reviewed = { ...proposal, accepted: true };
    const requests = responses(
      flags({ growth: true }), { sources: [source], proposals: [] }, proposal,
      { sources: [source], proposals: [proposal] }, reviewed, { sources: [source], proposals: [reviewed] },
    );
    render(<App />);

    fireEvent.change(await screen.findByLabelText("Change to try"), { target: { value: proposal.change } });
    fireEvent.click(screen.getByRole("button", { name: "Save proposal" }));
    fireEvent.click(await screen.findByRole("button", { name: "Accept proposal" }));

    expect(await screen.findByText("Accepted")).toBeDefined();
    expect(requests.mock.calls[2]?.[1]?.body).toBe('{"runId":"run-1","change":"Keep finished rows visible."}');
    expect(requests.mock.calls[4]?.[1]?.body).toBe('{"accepted":true}');
  });
});
