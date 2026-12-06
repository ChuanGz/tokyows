import { afterEach, describe, expect, it, vi } from "vitest";
import { message, ProjectError, projects, waitForProject } from "../api";

function stub(respond: (url: string, init?: RequestInit) => Response | Promise<Response>) {
  const fetchMock = vi.fn((url: string, init?: RequestInit) => Promise.resolve(respond(url, init)));
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("project api", () => {
  it.each([
    ["list", () => projects.list(), "GET", "/api/projects"],
    ["create", () => projects.create("ECOM", "Shop", ""), "POST", "/api/projects"],
    ["open", () => projects.open("ECOM", null), "POST", "/api/projects/open"],
    ["forget", () => projects.forget("A/B"), "DELETE", "/api/projects/A%2FB"],
    ["reload", () => projects.reload(), "POST", "/api/projects/reload"],
    ["forced reload", () => projects.reload(true), "POST", "/api/projects/reload?force=true"],
    ["settings", () => projects.settings(), "GET", "/api/project"],
    ["add repository", () => projects.addRepository("web", "", "https://x/y.git", ""), "POST", "/api/project/repositories"],
    ["update repository", () => projects.updateRepository("web", "/p", "main"), "PUT", "/api/project/repositories/web"],
    ["remove repository", () => projects.removeRepository("web"), "DELETE", "/api/project/repositories/web"],
    ["repository status", () => projects.repositoryStatus("web"), "GET", "/api/project/repositories/web/status"],
    ["save work items", () => projects.saveWorkItems("local", "", ""), "PUT", "/api/project/work-items"],
    ["save integration", () => projects.saveIntegration("github", true, {}), "PUT", "/api/project/integrations/github"],
    ["save team lead", () => projects.saveTeamLead("a.md", "x"), "PUT", "/api/project/team-lead/a.md"],
    ["assignments", () => projects.assignments(), "GET", "/api/project/assignments"],
    ["forget assignment", () => projects.forgetAssignment("local", "W 1"), "DELETE", "/api/project/assignments/local/W%201"],
    ["check github", () => projects.checkGitHub(), "POST", "/api/project/github/check"],
    ["sync github", () => projects.syncGitHub(), "POST", "/api/project/github/sync"],
  ])("%s calls the right endpoint", async (_name, call, method, url) => {
    const fetchMock = stub(() => Response.json({}));
    await call();
    expect(fetchMock).toHaveBeenCalledWith(url, expect.objectContaining({ method }));
  });

  it("sends empty optional fields as null", async () => {
    const fetchMock = stub(() => Response.json({}));
    await projects.addRepository("web", "", "", "");
    await projects.saveWorkItems("github", "", "");
    const bodies = fetchMock.mock.calls.map(([, init]) => JSON.parse(init?.body as string) as unknown);
    expect(bodies[0]).toEqual({ key: "web", path: null, url: null, defaultBranch: null });
    expect(bodies[1]).toEqual({ provider: "github", directory: null, repository: null });
  });

  it("returns null for an empty response body", async () => {
    stub(() => new Response(null, { status: 200 }));
    expect(await projects.reload()).toBeNull();
  });

  it("raises the server message, or the status line when there is none", async () => {
    stub(() => Response.json({ message: "Key taken." }, { status: 409 }));
    await expect(projects.create("A", "A", "")).rejects.toThrow(new ProjectError("Key taken."));
    stub(() => new Response("null", { status: 500, statusText: "Boom" }));
    await expect(projects.list()).rejects.toThrow("500 Boom");
  });

  it("converts any thrown value to text", () => {
    expect(message(new Error("bad"))).toBe("bad");
    expect(message("plain")).toBe("plain");
  });
});

describe("waitForProject", () => {
  it("resolves true as soon as the open project is the expected one", async () => {
    vi.useFakeTimers();
    stub(() => Response.json({ project: { key: "ECOM" } }));
    const result = waitForProject("ECOM", 3);
    await vi.advanceTimersByTimeAsync(1000);
    expect(await result).toBe(true);
  });

  it("treats a missing project as null", async () => {
    vi.useFakeTimers();
    stub(() => Response.json({ project: null }));
    const result = waitForProject(null, 3);
    await vi.advanceTimersByTimeAsync(1000);
    expect(await result).toBe(true);
  });

  it("gives up after the attempts when the server is down or answers an error", async () => {
    vi.useFakeTimers();
    stub(() => new Response("", { status: 503 }));
    const failed = waitForProject("ECOM", 2);
    await vi.advanceTimersByTimeAsync(2000);
    expect(await failed).toBe(false);

    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new Error("down"))));
    const down = waitForProject("ECOM", 2);
    await vi.advanceTimersByTimeAsync(2000);
    expect(await down).toBe(false);
  });
});
