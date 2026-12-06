import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { StartRunForm } from "../components/StartRunForm";
import { RunListPage } from "../pages/RunListPage";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const at = "2026-01-01T00:00:00Z";

const project = {
  project: { key: "ECOM", name: "Commerce System", root: "C:/ECOM", demo: false },
  repositories: [{ key: "web", path: "C:/web", defaultBranch: "main", direct: true }, { key: "api", path: "C:/api", defaultBranch: "main", direct: true }],
  workItems: { mode: "online", provider: "github", directory: "C:/ECOM/work-items", repository: null },
  integrations: {},
  teamLead: [],
  changesPending: false,
};

function serve(runs: unknown, start: () => Promise<Response> = () => Promise.resolve(Response.json({ succeeded: true, runId: "r9", message: "ok" })), settings: unknown = null) {
  const fetchMock = vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === "POST") return start();
    if (url === "/api/project") return Promise.resolve(settings === null ? new Response(null, { status: 404 }) : Response.json(settings));
    return Promise.resolve(Response.json(runs));
  });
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
    fireEvent.change(await screen.findByLabelText("Work item key"), { target: { value: "ECOM-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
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
    fireEvent.change(screen.getByLabelText("Work item key"), { target: { value: "ECOM-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    expect(await screen.findByText("Nope.")).toBeDefined();
    cleanup();
    serve([], () => Promise.reject(new Error("offline")));
    render(<StartRunForm onStarted={vi.fn()} />);
    fireEvent.change(screen.getByLabelText("Work item key"), { target: { value: "ECOM-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    expect(await screen.findByText("offline")).toBeDefined();
  });

  it("starts from the project's work item source and lets the operator pick a repository", async () => {
    const fetchMock = serve([], undefined, project);
    render(<StartRunForm onStarted={vi.fn()} />);
    const repository = await screen.findByLabelText("Repository");
    expect(screen.getByLabelText<HTMLSelectElement>("Source").value).toBe("github");
    fireEvent.change(repository, { target: { value: "api" } });
    fireEvent.change(screen.getByLabelText("Work item key"), { target: { value: "ECOM-02" } });
    fireEvent.click(screen.getByRole("button", { name: "Start run" }));
    await waitFor(() => { expect(fetchMock.mock.lastCall?.[1]?.method).toBe("POST"); });
    expect(JSON.parse(fetchMock.mock.lastCall?.[1]?.body as string)).toMatchObject({ source: "github", key: "ECOM-02", repositoryKey: "api" });
  });
});
