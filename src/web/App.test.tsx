import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";

const goal = {
  id: "reading-corner",
  title: "Set up a reading corner",
  summary: "Choose a quiet spot.",
  milestones: [{ title: "Choose a spot", complete: true }],
};

const report = {
  passed: true,
  steps: [{ key: "plan", label: "Check the plan", result: { passed: true, detail: "Ready." } }],
};

function mockResponses(...responses: Response[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockResolvedValueOnce(response);
  }
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function flags(goalWorkflow: boolean) {
  return Response.json({ goalWorkflow });
}

async function runFirstGoal() {
  fireEvent.click(await screen.findByRole("button", { name: "Run goal check" }));
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("Goal Tracker", () => {
  it("runs a sample and presents its evidence", async () => {
    const requests = mockResponses(flags(true), Response.json([goal]), Response.json(report));
    render(<App />);

    await runFirstGoal();

    expect(await screen.findByText("All checks passed")).toBeDefined();
    expect(screen.getByText("Ready.")).toBeDefined();
    expect(requests.mock.calls.map(([url]) => url)).toEqual([
      "/api/features", "/api/goals", "/api/goals/reading-corner/run",
    ]);
    expect(requests.mock.lastCall?.[1]?.method).toBe("POST");
  });

  it("shows the failed check and the action to take", async () => {
    mockResponses(flags(true), Response.json([goal]), Response.json({
      passed: false,
      steps: [{
        key: "progress",
        label: "Check progress",
        result: { passed: false, detail: "Complete the first milestone." },
      }],
    }));
    render(<App />);

    await runFirstGoal();

    expect(await screen.findByText("Needs attention")).toBeDefined();
    expect(screen.getByText("Complete the first milestone.")).toBeDefined();
  });

  it("hides the run control when the backend flag is off", async () => {
    const requests = mockResponses(flags(false));
    render(<App />);

    expect(await screen.findByText("Goal checks are turned off")).toBeDefined();
    expect(screen.queryByRole("button", { name: "Run goal check" })).toBeNull();
    expect(requests).toHaveBeenCalledTimes(1);
  });

  it("hides a stale run control when the server disables the feature", async () => {
    mockResponses(flags(true), Response.json([goal]), Response.json(
      { type: "urn:tokyows:feature-disabled" },
      { status: 404, headers: { "Content-Type": "application/problem+json" } },
    ));
    render(<App />);

    await runFirstGoal();

    expect(await screen.findByText("Goal checks are turned off")).toBeDefined();
    expect(screen.queryByRole("button", { name: "Run goal check" })).toBeNull();
  });

  it("recovers when refreshing availability after a request failure", async () => {
    mockResponses(new Response(null, { status: 503 }), flags(true), Response.json([goal]));
    render(<App />);

    expect(await screen.findByText("Couldn’t load sample goals")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Check again" }));

    expect(await screen.findByRole("button", { name: "Run goal check" })).toBeDefined();
  });

  it("keeps the run control available after an unexpected API failure", async () => {
    mockResponses(flags(true), Response.json([goal]), new Response(null, { status: 503 }));
    render(<App />);

    await runFirstGoal();

    expect(await screen.findByText("Couldn’t complete the check. Try again.")).toBeDefined();
    const button = screen.getByRole<HTMLButtonElement>("button", { name: "Run goal check" });
    expect(button.disabled).toBe(false);
  });
});
