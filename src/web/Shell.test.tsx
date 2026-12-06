import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";

const health = { status: "ready", workspace: "tokyows", operator: "Sample operator", flowProblems: [], teamProblems: [], integrations: {} };
const doctor = {
  ready: false,
  checkedAt: "2026-12-05T10:00:00Z",
  checks: [
    { category: "Tools", name: "git", status: "Ok", message: "git is available.", action: null },
    { category: "Agents", name: "claude", status: "Warning", message: "No agent CLI was found.", action: "Install an agent CLI or use demo mode." },
  ],
};

const project = { key: "ECOM", name: "Commerce System", root: "D:/Work/ECOM", demo: false };

function serve(flags: Record<string, boolean>, open: typeof project | null = project) {
  const routes: Record<string, unknown> = {
    "/api/features": { ...flags, project: open },
    "/api/projects": { current: open, projects: open ? [{ ...open, lastOpenedAt: null }] : [], defaultParent: "D:/Work", changesPending: false },
    "/api/health": health,
    "/api/doctor": doctor,
  };
  const fetchMock = vi.fn<typeof fetch>((input) => {
    const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
    const body = routes[url];
    return Promise.resolve(body === undefined ? new Response(null, { status: 404 }) : Response.json(body));
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

beforeEach(() => {
  window.location.hash = "";
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("Workbench shell", () => {
  it("lists only the enabled sections in the control room order", async () => {
    serve({ runs: true, settings: true, team: true, office: true });
    render(<App />);

    const nav = await screen.findByRole("navigation", { name: "Main" });
    const labels = within(nav).getAllByRole("link").map((link) => link.textContent);
    expect(labels).toEqual(["ECOM · Commerce System", "Runs", "Team", "Office", "Settings"]);
    expect(await within(nav).findByText(/Engine ready/)).toBeDefined();
  });

  it("opens the environment checks from the hash route", async () => {
    window.location.hash = "#/settings";
    serve({ settings: true });
    render(<App />);
    fireEvent.click(await screen.findByRole("tab", { name: "Checks" }));

    expect(await screen.findByText("No agent CLI was found.")).toBeDefined();
    expect(screen.getByText("Install an agent CLI or use demo mode.")).toBeDefined();
    expect(screen.getByRole("heading", { name: "Needs attention" })).toBeDefined();
  });

  it("asks for a project and makes no engine requests until one is open", async () => {
    const requests = serve({}, null);
    render(<App />);

    expect(await screen.findByRole("heading", { name: "Projects" })).toBeDefined();
    expect(await screen.findByText("No project yet. Create one below.")).toBeDefined();
    expect(within(screen.getByRole("navigation", { name: "Main" })).getByRole("link").textContent).toBe("Choose a project");
    expect(requests.mock.calls.map(([url]) => url)).not.toContain("/api/health");
  });

  it("opens the project list from the navigation", async () => {
    window.location.hash = "#/projects";
    serve({ runs: true });
    render(<App />);

    expect(await screen.findByText("D:/Work/ECOM")).toBeDefined();
    expect(screen.getByRole("button", { name: "Remove from list" })).toBeDefined();
    expect(within(screen.getByRole("table")).queryByRole("button", { name: "Open" })).toBeNull();
  });

  it("explains an unknown route", async () => {
    window.location.hash = "#/missing";
    serve({ settings: true });
    render(<App />);

    expect(await screen.findByText(/Page not found/)).toBeDefined();
  });
});
