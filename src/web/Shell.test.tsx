import { cleanup, render, screen, within } from "@testing-library/react";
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

function serve(flags: Record<string, boolean>) {
  const routes: Record<string, unknown> = {
    "/api/features": { workflowPlayground: false, ...flags },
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
    serve({ runs: true, settings: true, workflowPlayground: true, team: true, office: true });
    render(<App />);

    const nav = await screen.findByRole("navigation", { name: "Main" });
    const labels = within(nav).getAllByRole("link").map((link) => link.textContent);
    expect(labels).toEqual(["Runs", "Team", "Office", "Playground", "Settings"]);
    expect(await within(nav).findByText(/Engine ready/)).toBeDefined();
  });

  it("opens the environment checks from the hash route", async () => {
    window.location.hash = "#/settings";
    serve({ settings: true });
    render(<App />);

    expect(await screen.findByText("No agent CLI was found.")).toBeDefined();
    expect(screen.getByText("Install an agent CLI or use demo mode.")).toBeDefined();
    expect(screen.getByRole("heading", { name: "Needs attention" })).toBeDefined();
  });

  it("keeps the playground free of engine requests when only the playground is on", async () => {
    const requests = serve({ workflowPlayground: true });
    render(<App />);

    await screen.findByRole("navigation", { name: "Main" });
    expect(requests.mock.calls.map(([url]) => url)).not.toContain("/api/health");
  });

  it("explains an unknown route", async () => {
    window.location.hash = "#/missing";
    serve({ settings: true });
    render(<App />);

    expect(await screen.findByText(/Page not found/)).toBeDefined();
  });
});
