import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ConnectPage } from "../pages/ConnectPage";

type Handler = (body: unknown) => unknown;
interface Call {
  key: string;
  body: unknown;
}

function serve(routes: Record<string, Handler>): Call[] {
  const calls: Call[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn((path: string, init?: RequestInit) => {
      const key = `${init?.method ?? "GET"} ${path}`;
      const body: unknown = typeof init?.body === "string" ? JSON.parse(init.body) : undefined;
      calls.push({ key, body });
      const handler = routes[key];
      if (!handler) return Promise.resolve(new Response("", { status: 404, statusText: "Missing" }));
      const out = handler(body);
      return Promise.resolve(out instanceof Response ? out : Response.json(out));
    }),
  );
  return calls;
}

const asInput = (node: HTMLElement) => node as HTMLInputElement;

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const rule = { key: "api", name: "API", repositories: ["core"], paths: ["^src"], checklist: ["Check contracts"], relationships: [] };
const connections = {
  connections: [
    { name: "core", kind: "Repository", location: "/work/core", members: [], enabled: true, tokenEnv: null, tokenPresent: false, permittedOperations: [] },
    { name: "mono", kind: "Repository", location: "/work/mono", members: ["a", "b"], enabled: true, tokenEnv: null, tokenPresent: false, permittedOperations: [] },
    { name: "github", kind: "Platform", location: "", members: [], enabled: false, tokenEnv: "GH_TOKEN", tokenPresent: false, permittedOperations: [] },
    { name: "jira", kind: "Platform", location: "https://jira.test", members: [], enabled: true, tokenEnv: null, tokenPresent: false, permittedOperations: ["read", "comment"] },
    { name: "gitlab", kind: "Platform", location: "https://gl.test", members: [], enabled: true, tokenEnv: "GL_TOKEN", tokenPresent: true, permittedOperations: ["read"] },
  ],
  rules: { version: 1, domains: [rule] },
  history: [
    { version: 1, domains: 1, createdAt: new Date().toISOString(), actor: "ann", notes: null },
    { version: 0, domains: 0, createdAt: new Date().toISOString(), actor: "bob", notes: "seed" },
  ],
};

const asButton = (node: HTMLElement) => node as HTMLButtonElement;
const probeOf = (name: string, status = "Ok") => ({ name, status, detail: `${name} detail` });

describe("ConnectPage", () => {
  it("shows loading then the connection tables and versions", async () => {
    serve({ "GET /api/connections": () => connections });
    render(<ConnectPage />);
    expect(screen.getByText("Loading…")).toBeDefined();
    expect(await screen.findByText("/work/mono")).toBeDefined();
    expect(screen.getByText("a, b")).toBeDefined();
    expect(screen.getByText("One")).toBeDefined();
    expect(screen.getByText("Off")).toBeDefined();
    expect(screen.getByText("GH_TOKEN")).toBeDefined();
    expect(screen.getByText("Not set")).toBeDefined();
    expect(screen.getByText("Set")).toBeDefined();
    expect(screen.getByText("read, comment")).toBeDefined();
    expect(screen.getByText("seed")).toBeDefined();
    expect(screen.getByText("Domain rules · version 1")).toBeDefined();
    expect(screen.getAllByText("Not checked")).toHaveLength(5);
  });

  it("shows a load failure", async () => {
    serve({});
    render(<ConnectPage />);
    expect(await screen.findByText(/404 Missing/)).toBeDefined();
  });

  it("probes one connection and all connections", async () => {
    const statuses: Record<string, string> = { core: "Ok", mono: "Disabled", github: "Misconfigured", jira: "Unreachable", gitlab: "Other" };
    const calls = serve({
      "GET /api/connections": () => connections,
      ...Object.fromEntries(Object.keys(statuses).map((name) => [`POST /api/connections/${name}/probe`, () => probeOf(name, statuses[name])])),
    });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    fireEvent.click(screen.getAllByRole("button", { name: "Check" })[0] as HTMLElement);
    expect(await screen.findByText("core detail")).toBeDefined();
    fireEvent.click(screen.getByRole("button", { name: "Check all" }));
    expect(await screen.findByText("gitlab detail")).toBeDefined();
    expect(calls.filter((call) => call.key.endsWith("/probe"))).toHaveLength(6);
    expect(screen.getByText("Unreachable")).toBeDefined();
    expect(screen.getByText("Misconfigured")).toBeDefined();
  });

  it("edits rules, flags problems, and discards", async () => {
    serve({ "GET /api/connections": () => connections });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    const save = asButton(screen.getByRole("button", { name: "Save new version" }));
    expect(save.disabled).toBe(true);
    expect(screen.queryByRole("button", { name: "Discard" })).toBeNull();

    fireEvent.change(screen.getByLabelText("Domain name"), { target: { value: "" } });
    expect(await screen.findByText("api needs a name.")).toBeDefined();
    expect(save.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText("Domain name"), { target: { value: "Public API" } });
    expect(save.disabled).toBe(false);

    fireEvent.click(screen.getByRole("checkbox", { name: "mono" }));
    expect(asInput(screen.getByRole("checkbox", { name: "mono" })).checked).toBe(true);
    fireEvent.click(screen.getByRole("checkbox", { name: "mono" }));
    fireEvent.change(screen.getByLabelText(/Path patterns/), { target: { value: "^src\n(" } });
    expect(await screen.findByText(/not a valid regular expression/)).toBeDefined();
    fireEvent.change(screen.getByLabelText(/Checklist/), { target: { value: "" } });
    expect(await screen.findByText("api needs at least one checklist item.")).toBeDefined();
    fireEvent.change(screen.getByLabelText(/Related domains/), { target: { value: "Ghost, api" } });
    expect(await screen.findByText("api: related domain 'ghost' does not exist.")).toBeDefined();

    fireEvent.click(screen.getByRole("button", { name: "Discard" }));
    expect(asInput(screen.getByLabelText("Domain name")).value).toBe("API");
    expect(screen.queryByRole("button", { name: "Discard" })).toBeNull();
  });

  it("adds, renames, and removes domains", async () => {
    serve({ "GET /api/connections": () => connections });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    fireEvent.click(screen.getByRole("button", { name: "Add domain" }));
    expect(screen.getAllByLabelText("Domain key")).toHaveLength(2);
    expect((screen.getAllByLabelText("Domain key")[1] as HTMLInputElement).value).toBe("domain-2");
    fireEvent.change(screen.getAllByLabelText("Domain key")[1] as HTMLElement, { target: { value: " Billing " } });
    expect((screen.getAllByLabelText("Domain key")[1] as HTMLInputElement).value).toBe("billing");
    fireEvent.click(screen.getAllByRole("button", { name: "Remove" })[0] as HTMLElement);
    expect(screen.getAllByLabelText("Domain key")).toHaveLength(1);
    fireEvent.click(screen.getByRole("button", { name: "Remove" }));
    expect(await screen.findByText(/No domain rules yet/)).toBeDefined();
  });

  it("saves a new rules version and refreshes", async () => {
    let saved = false;
    const calls = serve({
      "GET /api/connections": () => (saved ? { ...connections, rules: { version: 2, domains: [{ ...rule, name: "Public API" }] } } : connections),
      "PUT /api/connections/rules": () => {
        saved = true;
        return { succeeded: true, value: null, message: "Saved version 2.", error: null, problems: [] };
      },
    });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    fireEvent.change(screen.getByLabelText("Domain name"), { target: { value: "Public API" } });
    fireEvent.change(screen.getByLabelText("Version notes"), { target: { value: "rename" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Saved version 2.")).toBeDefined();
    expect(await screen.findByText("Domain rules · version 2")).toBeDefined();
    const put = calls.find((call) => call.key === "PUT /api/connections/rules");
    expect(put?.body).toMatchObject({ expectedVersion: 1, notes: "rename" });
    expect(asInput(screen.getByLabelText("Version notes")).value).toBe("");
  });

  it("reports a version conflict and a failed save", async () => {
    let outcome: unknown = { succeeded: false, value: null, message: "Rules changed.", error: "Conflict", problems: ["Reload first."] };
    serve({ "GET /api/connections": () => connections, "PUT /api/connections/rules": () => outcome });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    fireEvent.change(screen.getByLabelText("Domain name"), { target: { value: "Changed" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Rules changed. Reload first.")).toBeDefined();
    outcome = { succeeded: false, value: null, message: "Rejected.", error: "Invalid", problems: [] };
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Rejected.")).toBeDefined();
  });

  it("previews the routing for a repository", async () => {
    const calls = serve({
      "GET /api/connections": () => connections,
      "POST /api/connections/route": (body) =>
        (body as { text: string }).text === "nothing"
          ? { domains: [], paths: [] }
          : { domains: [{ key: "api", name: "API", related: true, reason: "matched src", checklist: ["Check contracts"] }, { key: "ui", name: "UI", related: false, reason: "direct", checklist: [] }], paths: ["src/a.ts"] },
    });
    render(<ConnectPage />);
    await screen.findByText("/work/mono");
    fireEvent.change(screen.getByPlaceholderText(/Paste changed paths/), { target: { value: "nothing" } });
    fireEvent.click(screen.getByRole("button", { name: "Route" }));
    expect(await screen.findByText(/No domain matches \(no paths found\)/)).toBeDefined();
    fireEvent.change(screen.getByLabelText("Repository"), { target: { value: "mono" } });
    fireEvent.change(screen.getByPlaceholderText(/Paste changed paths/), { target: { value: "src/a.ts" } });
    fireEvent.click(screen.getByRole("button", { name: "Route" }));
    expect(await screen.findByText("Related")).toBeDefined();
    expect(screen.getByText("matched src")).toBeDefined();
    expect(screen.getByText("Check contracts", { selector: "li" })).toBeDefined();
    await waitFor(() => { expect(calls.filter((call) => call.key === "POST /api/connections/route")).toHaveLength(2); });
    expect(calls.filter((call) => call.key === "POST /api/connections/route")[1]?.body).toMatchObject({ repositoryKey: "mono" });
  });
});
