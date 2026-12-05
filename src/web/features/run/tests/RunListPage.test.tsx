import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { StartRunForm } from "../components/StartRunForm";
import { RunListPage } from "../pages/RunListPage";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const at = "2026-01-01T00:00:00Z";

function serve(runs: unknown, start: () => Promise<Response> = () => Promise.resolve(Response.json({ succeeded: true, runId: "r9", message: "ok" }))) {
  const fetchMock = vi.fn((_url: string, init?: RequestInit) => (init?.method === "POST" ? start() : Promise.resolve(Response.json(runs))));
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

describe("RunListPage", () => {
  it("lists runs", async () => {
    serve([
      { id: "r1", workLabel: "One", state: "Running", stageNumber: 2, stageKey: "design", startedBy: "sam", createdAt: at, updatedAt: at },
      { id: "r2", workLabel: "Two", state: "Done", stageNumber: 0, stageKey: null, startedBy: "sam", createdAt: at, updatedAt: at },
    ]);
    render(<RunListPage />);
    expect(await screen.findByText("One")).toBeDefined();
    expect(screen.getByText("2 · design")).toBeDefined();
    expect(screen.getByText("—")).toBeDefined();
  });

  it("shows empty and failing states", async () => {
    serve([]);
    render(<RunListPage />);
    expect(await screen.findByText("No runs yet.")).toBeDefined();
    cleanup();
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(new Response("", { status: 500, statusText: "Boom" }))));
    render(<RunListPage />);
    expect(await screen.findByText(/500 Boom/)).toBeDefined();
  });

  it("opens the run it started", async () => {
    serve([]);
    render(<RunListPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Start run" }));
    await waitFor(() => { expect(window.location.hash).toBe("#/runs/r9"); });
  });
});

describe("StartRunForm", () => {
  it("sends the chosen source and key", async () => {
    const fetchMock = serve([]);
    const onStarted = vi.fn();
    render(<StartRunForm onStarted={onStarted} />);
    fireEvent.change(screen.getByLabelText("Source"), { target: { value: "jira" } });
    fireEvent.change(screen.getByLabelText("Work item key"), { target: { value: " A-1 " } });
    expect(screen.getByPlaceholderText("PROJECT-123")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    await waitFor(() => { expect(onStarted).toHaveBeenCalledWith("r9"); });
    expect(JSON.parse(fetchMock.mock.lastCall?.[1]?.body as string)).toMatchObject({ source: "jira", key: "A-1" });
  });

  it("shows the engine message or the thrown error", async () => {
    serve([], () => Promise.resolve(Response.json({ succeeded: false, runId: null, message: "Nope." })));
    render(<StartRunForm onStarted={vi.fn()} />);
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    expect(await screen.findByText("Nope.")).toBeDefined();
    cleanup();
    serve([], () => Promise.reject(new Error("offline")));
    render(<StartRunForm onStarted={vi.fn()} />);
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    expect(await screen.findByText("offline")).toBeDefined();
  });
});
