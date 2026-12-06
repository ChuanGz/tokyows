import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

vi.mock("../api", async (original) => ({
  ...(await original<typeof import("../api")>()),
  waitForProject: vi.fn(() => Promise.resolve(false)),
}));

import { ProjectSettings } from "../ProjectSettings";
import { ProjectsPage } from "../ProjectsPage";

const summary = { key: "ECOM", name: "Shop", root: "/p/ECOM", demo: false };
const settings = (patch = {}) => ({
  project: summary,
  repositories: [{ key: "web", path: "/p/web", defaultBranch: "main", direct: true }, { key: "api", path: "/p/api", defaultBranch: null, direct: true }],
  workItems: { mode: "offline", provider: "local", directory: "/p/work", repository: null },
  integrations: { github: { enabled: true, settings: { owner: "acme", repository: "shop", tokenEnv: "GH", labels: ["a", 5, "b"] } }, jira: { enabled: false, settings: { baseUrl: "https://j", spaces: "ECOM" } } },
  teamLead: [{ name: "guide.md", content: "Be kind.", updatedAt: "2026-01-01" }, { name: "rules.md", content: "Rules.", updatedAt: "2026-01-01" }],
  changesPending: false,
  ...patch,
});
const assignment = { source: "local", workKey: "W-1", repositoryKey: "web", origin: "agent", reason: "UI work", updatedAt: "2026-01-01" };

function rowOf(element: HTMLElement): HTMLElement {
  const row = element.closest("tr");
  if (!row) throw new Error("Not inside a table row.");
  return row;
}

type Route = (body: unknown, url: string) => Response;

function serve(routes: Record<string, Route>) {
  const calls: { method: string; url: string; body: unknown }[] = [];
  vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
    const method = init?.method ?? "GET";
    const body = init?.body ? JSON.parse(init.body as string) as unknown : null;
    calls.push({ method, url, body });
    const route = routes[`${method} ${url}`];
    return Promise.resolve(route ? route(body, url) : Response.json({}));
  }));
  return calls;
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("ProjectSettings", () => {
  const base = (extra: Record<string, Route> = {}, patch = {}) => serve({
    "GET /api/project": () => Response.json(settings(patch)),
    "GET /api/project/assignments": () => Response.json([assignment]),
    ...extra,
  });

  it("shows why settings could not load", async () => {
    serve({ "GET /api/project": () => new Response("", { status: 500, statusText: "Boom" }) });
    render(<ProjectSettings />);
    expect(await screen.findByText("500 Boom")).toBeDefined();
  });

  it("checks, adds and removes repositories", async () => {
    const calls = base({
      "GET /api/project/repositories/web/status": () => Response.json({ path: "/p/web", exists: true, isGitRoot: true, branch: "main", defaultBranch: "main", remote: null, clean: false, problem: null }),
      "GET /api/project/repositories/api/status": () => new Response("", { status: 404, statusText: "Gone" }),
    });
    render(<ProjectSettings />);
    const web = rowOf(await screen.findByText("web", { selector: "strong" }));
    fireEvent.click(within(web).getByRole("button", { name: "Check" }));
    expect(await screen.findByText("Uncommitted changes")).toBeDefined();
    const api = rowOf(screen.getByText("api", { selector: "strong" }));
    fireEvent.click(within(api).getByRole("button", { name: "Check" }));
    expect(await screen.findByText("404 Gone")).toBeDefined();
    fireEvent.click(within(web).getByRole("button", { name: "Remove" }));
    await waitFor(() => { expect(calls.some((call) => call.method === "DELETE" && call.url === "/api/project/repositories/web")).toBe(true); });

    const add = screen.getByRole<HTMLButtonElement>("button", { name: "Add repository" });
    expect(add.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText("frontend"), { target: { value: " docs " } });
    fireEvent.change(screen.getByPlaceholderText("https://github.com/owner/repository.git"), { target: { value: "https://x/d.git" } });
    fireEvent.change(screen.getByPlaceholderText("D:\\Work\\commerce-system"), { target: { value: " /p/docs " } });
    fireEvent.change(screen.getByPlaceholderText("Read from the repository"), { target: { value: "trunk" } });
    fireEvent.click(add);
    await waitFor(() => { expect(calls.find((call) => call.method === "POST")?.body).toEqual({ key: "docs", path: "/p/docs", url: "https://x/d.git", defaultBranch: "trunk" }); });
    await waitFor(() => { expect(screen.getByPlaceholderText<HTMLInputElement>("frontend").value).toBe(""); });
  });

  it("describes repositories that are missing or problematic and an empty list", async () => {
    base({
      "GET /api/project/repositories/web/status": () => Response.json({ path: "/p/web", exists: false, isGitRoot: false, branch: null, defaultBranch: null, remote: null, clean: true, problem: "Folder is missing." }),
    });
    render(<ProjectSettings />);
    expect((await screen.findAllByText("Not checked")).length).toBe(2);
    fireEvent.click(within(rowOf(screen.getByText("web", { selector: "strong" }))).getByRole("button", { name: "Check" }));
    expect(await screen.findByText("Folder is missing.")).toBeDefined();
    cleanup();
    base({}, { repositories: [] });
    render(<ProjectSettings />);
    expect(await screen.findByText("No repository yet.")).toBeDefined();
  });

  it("saves the work item source and hides the folder for online sources", async () => {
    const calls = base();
    render(<ProjectSettings />);
    await screen.findByText("Work items");
    fireEvent.change(screen.getByLabelText("Folder"), { target: { value: " /p/other " } });
    fireEvent.change(screen.getByLabelText("Repository for every work item"), { target: { value: "web" } });
    fireEvent.click(screen.getByRole("button", { name: "Save work items" }));
    await waitFor(() => { expect(calls.find((call) => call.url === "/api/project/work-items")?.body).toEqual({ provider: "local", directory: "/p/other", repository: "web" }); });
    fireEvent.change(screen.getByLabelText("Source"), { target: { value: "github" } });
    expect(screen.queryByLabelText("Folder")).toBeNull();
  });

  it("saves GitHub and Jira and reports the connection check and the issue sync", async () => {
    const calls = base({
      "POST /api/project/github/check": () => Response.json({ connected: true, tokenMethod: "gh", issuesFound: null, expectedIssues: 3, steps: [{ name: "Token", status: "Passed", message: "ok" }, { name: "Issues", status: "Failed", message: "no" }, { name: "Labels", status: "Skipped", message: "-" }] }),
      "POST /api/project/github/sync": () => Response.json({ items: [{ key: "W-1", outcome: "Created", number: 7, url: "https://gh/7", message: "" }, { key: "W-2", outcome: "Failed", number: null, url: null, message: "denied" }], error: null, created: 1, linked: 0, failed: 1 }),
    });
    render(<ProjectSettings />);
    await screen.findByText("GitHub Issues");
    fireEvent.change(screen.getByLabelText("Owner"), { target: { value: " org " } });
    fireEvent.click(screen.getByLabelText("Use GitHub Issues"));
    fireEvent.click(screen.getByRole("button", { name: "Save GitHub" }));
    await waitFor(() => { expect(calls.find((call) => call.url === "/api/project/integrations/github")?.body).toEqual({ enabled: false, settings: { owner: "org", repository: "shop", tokenEnv: "GH", labels: ["a", "b"], useGhCli: true } }); });

    fireEvent.click(screen.getByRole("button", { name: "Check connection" }));
    expect(await screen.findByText(/Connected · 0 of 3 work items/)).toBeDefined();
    expect(screen.getByText("Skipped")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Create issues from work items" }));
    expect(await screen.findByText("1 created, 0 already on GitHub, 1 failed.")).toBeDefined();
    expect(screen.getByRole("link", { name: "#7" })).toBeDefined();
    expect(screen.getByText(/denied/)).toBeDefined();

    fireEvent.change(screen.getByLabelText("Site URL"), { target: { value: " https://acme " } });
    fireEvent.change(screen.getByLabelText("Project keys"), { target: { value: "A, B ,," } });
    fireEvent.click(screen.getByLabelText("Use Jira"));
    fireEvent.click(screen.getByRole("button", { name: "Save Jira" }));
    await waitFor(() => { expect(calls.find((call) => call.url === "/api/project/integrations/jira")?.body).toEqual({ enabled: true, settings: { baseUrl: "https://acme", spaces: ["A", "B"], tokenEnv: "" } }); });
  });

  it("shows a sync that failed as a whole and a disconnected check", async () => {
    base({
      "POST /api/project/github/check": () => Response.json({ connected: false, tokenMethod: "none", issuesFound: 0, expectedIssues: 0, steps: [] }),
      "POST /api/project/github/sync": () => Response.json({ items: [], error: "No token.", created: 0, linked: 0, failed: 0 }),
    });
    render(<ProjectSettings />);
    await screen.findByText("GitHub Issues");
    fireEvent.click(screen.getByRole("button", { name: "Check connection" }));
    expect(await screen.findByText(/Not connected/)).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Create issues from work items" }));
    expect(await screen.findByText("No token.")).toBeDefined();
  });

  it("lists and forgets repository assignments, and reports a failure", async () => {
    const calls = base();
    render(<ProjectSettings />);
    expect(await screen.findByText("UI work")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Forget" }));
    await waitFor(() => { expect(calls.some((call) => call.method === "DELETE" && call.url === "/api/project/assignments/local/W-1")).toBe(true); });
    cleanup();
    serve({ "GET /api/project": () => Response.json(settings()), "GET /api/project/assignments": () => new Response("", { status: 500, statusText: "Bad" }) });
    render(<ProjectSettings />);
    expect(await screen.findByText("500 Bad")).toBeDefined();
    cleanup();
    serve({ "GET /api/project": () => Response.json(settings()), "GET /api/project/assignments": () => Response.json([]) });
    render(<ProjectSettings />);
    expect(await screen.findByText("No work item has a repository yet.")).toBeDefined();
  });

  it("switches between Team Lead documents and saves the edited one", async () => {
    const calls = base();
    render(<ProjectSettings />);
    const field = await screen.findByLabelText("guide.md");
    const save = screen.getByRole<HTMLButtonElement>("button", { name: "Save guide.md" });
    expect(save.disabled).toBe(true);
    fireEvent.change(field, { target: { value: "Be kinder." } });
    fireEvent.click(save);
    await waitFor(() => { expect(calls.find((call) => call.url === "/api/project/team-lead/guide.md")?.body).toEqual({ content: "Be kinder." }); });
    fireEvent.click(screen.getByRole("button", { name: "rules.md" }));
    expect((await screen.findByLabelText<HTMLTextAreaElement>("rules.md")).value).toBe("Rules.");
  });

  it("omits Team Lead guidance when there are no documents", async () => {
    base({}, { teamLead: [] });
    render(<ProjectSettings />);
    await screen.findByText("Work items");
    expect(screen.queryByText("Team Lead guidance")).toBeNull();
  });

  it("offers a reload when saved changes are pending and reports an unresponsive restart", async () => {
    const calls = base({}, { changesPending: true });
    render(<ProjectSettings />);
    fireEvent.click(await screen.findByRole("button", { name: "Reload to apply" }));
    expect(await screen.findByText(/did not come back/)).toBeDefined();
    expect(calls.some((call) => call.url === "/api/projects/reload")).toBe(true);
  });

  it("keeps the edit and shows the error when an action fails", async () => {
    base({ "PUT /api/project/work-items": () => Response.json({ message: "Folder is invalid." }, { status: 400 }) });
    render(<ProjectSettings />);
    await screen.findByText("Work items");
    fireEvent.click(screen.getByRole("button", { name: "Save work items" }));
    expect(await screen.findByText("Folder is invalid.")).toBeDefined();
  });
});

describe("ProjectsPage", () => {
  const list = { current: summary, projects: [{ key: "ECOM", name: "Shop", root: "C:\\p\\ECOM", lastOpenedAt: null }, { key: "DOCS", name: "Docs", root: "C:\\p\\DOCS", lastOpenedAt: null }], defaultParent: "C:\\p", changesPending: false };

  it("lists projects, opens another and removes one", async () => {
    const calls = serve({ "GET /api/projects": () => Response.json(list) });
    render(<ProjectsPage current={summary} />);
    const docs = rowOf(await screen.findByText("DOCS"));
    expect(screen.getAllByText("Open").length).toBeGreaterThan(0);
    fireEvent.click(within(docs).getByRole("button", { name: "Open" }));
    expect(await screen.findByText(/did not come back/)).toBeDefined();
    expect(calls.find((call) => call.url === "/api/projects/open")?.body).toEqual({ key: "DOCS", root: null });
    fireEvent.click(within(docs).getByRole("button", { name: "Remove from list" }));
    await waitFor(() => { expect(calls.some((call) => call.method === "DELETE" && call.url === "/api/projects/DOCS")).toBe(true); });
  });

  it("removing the open project reloads into none", async () => {
    const calls = serve({ "GET /api/projects": () => Response.json(list) });
    render(<ProjectsPage current={summary} />);
    const ecom = rowOf(await screen.findByText("ECOM", { selector: "strong" }));
    fireEvent.click(within(ecom).getByRole("button", { name: "Remove from list" }));
    await waitFor(() => { expect(calls.some((call) => call.method === "DELETE" && call.url === "/api/projects/ECOM")).toBe(true); });
  });

  it("creates a project with a normalised key and the folder placeholder", async () => {
    const calls = serve({ "GET /api/projects": () => Response.json(list) });
    render(<ProjectsPage current={null} />);
    await screen.findByText("Create a project");
    fireEvent.change(screen.getAllByPlaceholderText("ECOM")[0] as HTMLElement, { target: { value: " shop " } });
    expect(screen.getByPlaceholderText("C:\\p\\SHOP")).toBeDefined();
    fireEvent.change(screen.getByPlaceholderText("Commerce System"), { target: { value: " Shop " } });
    fireEvent.click(screen.getByRole("button", { name: "Create and open" }));
    await waitFor(() => { expect(calls.find((call) => call.method === "POST" && call.url === "/api/projects")?.body).toEqual({ key: "SHOP", name: "Shop", root: null }); });
  });

  it("opens an existing folder", async () => {
    const calls = serve({ "GET /api/projects": () => Response.json({ ...list, projects: [], defaultParent: "/p" }) });
    render(<ProjectsPage current={null} />);
    expect(await screen.findByText("No project yet. Create one below.")).toBeDefined();
    fireEvent.change(screen.getByLabelText("Folder with project.db"), { target: { value: " /p/old " } });
    fireEvent.change(screen.getByLabelText("Its project key"), { target: { value: "old" } });
    fireEvent.click(screen.getByRole("button", { name: "Open folder" }));
    await waitFor(() => { expect(calls.find((call) => call.url === "/api/projects/open")?.body).toEqual({ key: null, root: "/p/old" }); });
  });

  it("shows the error when listing or acting fails", async () => {
    serve({ "GET /api/projects": () => new Response("", { status: 500, statusText: "Down" }) });
    render(<ProjectsPage current={null} />);
    expect(await screen.findByText("500 Down")).toBeDefined();
    cleanup();
    serve({ "GET /api/projects": () => Response.json(list), "POST /api/projects/open": () => Response.json({ message: "No project.db." }, { status: 400 }) });
    render(<ProjectsPage current={null} />);
    fireEvent.click(within(rowOf(await screen.findByText("DOCS"))).getByRole("button", { name: "Open" }));
    expect(await screen.findByText("No project.db.")).toBeDefined();
  });
});
