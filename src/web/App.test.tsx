import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import type { RunState } from "./api";

const sample = {
  id: "sample-one",
  project: "Sample project",
  title: "Improve a sample screen",
  request: "Show an action when the list is empty.",
};

const plan = { key: "plan", label: "Plan", result: { passed: true, detail: "Check that the action appears." } };
const implementation = {
  key: "implementation",
  label: "Implementation",
  result: { passed: true, detail: "The recorded implementation added the action." },
};
const verification = {
  key: "verification",
  label: "Verification",
  result: { passed: false, detail: "The recorded check found that the action was missing." },
};

function report(state: RunState, steps = [plan]) {
  return Response.json({ id: "run-1", report: { state, gate: state === "awaitingApproval" ? "plan" : null, steps } });
}

function mockResponses(...responses: Response[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockResolvedValueOnce(response);
  }
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function flags(workflowPlayground: boolean) {
  return Response.json({ workflowPlayground });
}

async function start() {
  fireEvent.click(await screen.findByRole("button", { name: "Start workflow" }));
}

async function approve() {
  fireEvent.click(await screen.findByRole("button", { name: "Approve plan" }));
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("Agent Workflow Playground", () => {
  it("waits for plan approval and then renders the later stages", async () => {
    const requests = mockResponses(
      flags(true),
      Response.json([sample]),
      report("awaitingApproval"),
      report("passed", [plan, implementation]),
    );
    render(<App />);

    await start();

    expect(await screen.findByText("Waiting for plan approval")).toBeDefined();
    expect(screen.queryByText("Implementation")).toBeNull();
    await approve();

    expect(await screen.findByText("Workflow complete")).toBeDefined();
    expect(screen.getByText(implementation.result.detail)).toBeDefined();
    expect(requests.mock.calls.map(([url]) => url)).toEqual([
      "/api/features", "/api/playground/samples", "/api/playground/samples/sample-one/runs",
      "/api/playground/runs/run-1/decision",
    ]);
    expect(requests.mock.lastCall?.[1]?.body).toBe('{"gate":"plan","approved":true}');
  });

  it("shows the verification evidence when an approved run stops", async () => {
    mockResponses(flags(true), Response.json([sample]), report("awaitingApproval"),
      report("stopped", [plan, implementation, verification]));
    render(<App />);

    await start();
    await approve();

    expect(await screen.findByText("Workflow stopped")).toBeDefined();
    expect(screen.getByText(verification.result.detail)).toBeDefined();
    expect(screen.queryByText("Feedback")).toBeNull();
  });

  it("shows rejection without displaying implementation", async () => {
    const requests = mockResponses(flags(true), Response.json([sample]), report("awaitingApproval"), report("rejected"));
    render(<App />);

    await start();
    fireEvent.click(await screen.findByRole("button", { name: "Reject plan" }));

    expect(await screen.findByText("Plan rejected")).toBeDefined();
    expect(screen.queryByText("Implementation")).toBeNull();
    expect(requests.mock.lastCall?.[1]?.body).toBe('{"gate":"plan","approved":false}');
  });

  it("hides the run control when the server flag is off", async () => {
    const requests = mockResponses(flags(false));
    render(<App />);

    expect(await screen.findByText("Workflow playground is turned off")).toBeDefined();
    expect(screen.queryByRole("button", { name: "Start workflow" })).toBeNull();
    expect(requests).toHaveBeenCalledTimes(1);
  });

  it("hides stale decision controls when the server disables the feature", async () => {
    mockResponses(flags(true), Response.json([sample]), report("awaitingApproval"), Response.json(
      { type: "urn:tokyows:feature-disabled" },
      { status: 404, headers: { "Content-Type": "application/problem+json" } },
    ));
    render(<App />);

    await start();
    await approve();

    expect(await screen.findByText("Workflow playground is turned off")).toBeDefined();
    expect(screen.queryByRole("button", { name: "Approve plan" })).toBeNull();
  });

  it("recovers when refreshing availability after a request failure", async () => {
    mockResponses(new Response(null, { status: 503 }), flags(true), Response.json([sample]));
    render(<App />);

    expect(await screen.findByText("Couldn’t load work items")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Check again" }));

    expect(await screen.findByRole("button", { name: "Start workflow" })).toBeDefined();
  });

  it("opens stored run evidence from the history panel", async () => {
    mockResponses(Response.json({ workflowPlayground: false, runHistory: true }), Response.json([{
      id: "run-1", project: "Sample project", title: "Earlier work",
      report: { state: "passed", gate: null, steps: [plan] },
      timeline: [{ sequence: 1, label: "Plan", detail: "Recorded plan.", attemptId: "attempt-1" }],
    }]));
    render(<App />);

    expect(await screen.findByText("Recorded plan.")).toBeDefined();
    expect(screen.getByText("Attempt attempt-1")).toBeDefined();
  });

  it("keeps a decision available after an unexpected API failure", async () => {
    mockResponses(flags(true), Response.json([sample]), report("awaitingApproval"), new Response(null, { status: 503 }));
    render(<App />);

    await start();
    await approve();

    expect(await screen.findByText("Couldn’t complete the request. Try again.")).toBeDefined();
    const button = screen.getByRole<HTMLButtonElement>("button", { name: "Approve plan" });
    expect(button.disabled).toBe(false);
  });
});
