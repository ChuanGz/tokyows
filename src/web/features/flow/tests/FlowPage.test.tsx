import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { StageDefinition } from "../../../engine-client/types";
import { StageEditor } from "../components/StageEditor";
import { FlowPage } from "../pages/FlowPage";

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
const asButton = (node: HTMLElement) => node as HTMLButtonElement;

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

function stage(number: number, key: string, change: Partial<StageDefinition> = {}): StageDefinition {
  return {
    number, key, name: key.charAt(0).toUpperCase() + key.slice(1), label: `${String(number)} · ${key}`, ownerRole: "dev", assignments: {},
    outputKind: "Analysis", goal: "g", purpose: "p", expectedOutput: "e", needsWorkspace: false, gateAfter: null, reworkTargets: [],
    ...change,
  };
}

const active = {
  key: "delivery",
  name: "Delivery",
  description: "Ship it.",
  version: "v2",
  stages: [stage(1, "analyze"), stage(2, "design", { gateAfter: "approval", reworkTargets: ["analyze"] }), stage(3, "build", { ownerRole: null, assignments: { backend: "qa" } })],
  limits: { failuresBeforeGuidance: 2, attemptsAfterGuidance: 3, maxReworksPerRun: 4, upstreamAlertThreshold: 5 },
};
const now = new Date().toISOString();
const flowView = {
  active,
  problems: [],
  revision: 2,
  history: [
    { revision: 2, version: "v2", createdAt: now, actor: "ann", notes: null },
    { revision: 1, version: "v1", createdAt: now, actor: "bob", notes: "first cut" },
  ],
};
const team = { current: { agents: [{ roleKey: "dev" }, { roleKey: "qa" }] }, agents: [{ roleKey: "dev", label: "Developer" }], problems: [], history: [] };

const ok = { succeeded: true, value: null, message: "Flow activated.", error: null, problems: [] };
const edit = () => fireEvent.click(screen.getByRole("button", { name: "Edit as new version" }));
const baseRoutes = { "GET /api/flow": () => flowView, "GET /api/team": () => team };

describe("FlowPage", () => {
  it("shows loading, the active flow, limits, and revisions", async () => {
    serve(baseRoutes);
    render(<FlowPage />);
    expect(screen.getByText("Loading…")).toBeDefined();
    expect(await screen.findByText("Delivery flow")).toBeDefined();
    expect(screen.getByText("Valid")).toBeDefined();
    expect(screen.getByText("first cut")).toBeDefined();
    expect(screen.getAllByRole("button", { name: "Roll back to this" })).toHaveLength(1);
    expect(screen.getByText("Goal failures before the Agent asks the Team Lead")).toBeDefined();
  });

  it("shows a load failure", async () => {
    serve({ "GET /api/team": () => team });
    render(<FlowPage />);
    expect(await screen.findByText(/404 Missing/)).toBeDefined();
  });

  it("lists problems of the active flow", async () => {
    serve({ ...baseRoutes, "GET /api/flow": () => ({ ...flowView, problems: [{ subject: "design", message: "has no owner" }] }), "GET /api/team": () => new Response("", { status: 500 }) });
    render(<FlowPage />);
    expect(await screen.findByText("design: has no owner")).toBeDefined();
    expect(screen.getByText("1 problems")).toBeDefined();
  });

  it("rolls back and reports the result", async () => {
    let outcome: unknown = ok;
    const calls = serve({ ...baseRoutes, "POST /api/flow/rollback": () => outcome });
    render(<FlowPage />);
    await screen.findByText("Delivery flow");
    fireEvent.click(screen.getByRole("button", { name: "Roll back to this" }));
    expect(await screen.findByText("Flow activated.")).toBeDefined();
    expect(calls.find((call) => call.key === "POST /api/flow/rollback")?.body).toMatchObject({ expectedRevision: 2, toRevision: 1 });
    outcome = { succeeded: false, value: null, message: "Revision moved.", error: "Conflict", problems: ["Reload"] };
    fireEvent.click(screen.getByRole("button", { name: "Roll back to this" }));
    expect(await screen.findByText("Revision moved.", { exact: false })).toBeDefined();
    expect(screen.getByText("Reload")).toBeDefined();
  });

  it("validates a draft, activates it, and clears the draft", async () => {
    const calls = serve({ ...baseRoutes, "POST /api/flow/validate": () => [], "PUT /api/flow": () => ok });
    render(<FlowPage />);
    await screen.findByText("Delivery flow");
    edit();
    expect(asButton(screen.getByRole("button", { name: "Activate" })).disabled).toBe(true);
    fireEvent.change(screen.getByLabelText("Name of stage 1"), { target: { value: "Discover" } });
    expect(await screen.findByText("The draft is valid and can be activated.", {}, { timeout: 3000 })).toBeDefined();
    fireEvent.change(screen.getByLabelText("Version notes"), { target: { value: "rename" } });
    fireEvent.click(screen.getByRole("button", { name: "Activate" }));
    expect(await screen.findByText("Flow activated.")).toBeDefined();
    expect(calls.find((call) => call.key === "PUT /api/flow")?.body).toMatchObject({ expectedRevision: 2, notes: "rename" });
    expect(await screen.findByRole("button", { name: "Edit as new version" })).toBeDefined();
  });

  it("blocks activation on problems and keeps the draft after a conflict", async () => {
    let problems: unknown = [{ subject: "stage-4", message: "needs a goal" }];
    serve({ ...baseRoutes, "POST /api/flow/validate": () => problems, "PUT /api/flow": () => ({ succeeded: false, value: null, message: "Conflict!", error: "Conflict", problems: [] }) });
    render(<FlowPage />);
    await screen.findByText("Delivery flow");
    edit();
    fireEvent.click(screen.getByRole("button", { name: "Add stage" }));
    expect(await screen.findByText("stage-4: needs a goal", {}, { timeout: 3000 })).toBeDefined();
    expect(asButton(screen.getByRole("button", { name: "Activate" })).disabled).toBe(true);
    problems = [];
    fireEvent.change(screen.getByLabelText("Name of stage 4"), { target: { value: "Extra" } });
    await screen.findByText("The draft is valid and can be activated.", {}, { timeout: 3000 });
    fireEvent.click(screen.getByRole("button", { name: "Activate" }));
    expect(await screen.findByText("Conflict!")).toBeDefined();
    expect(screen.getByRole("button", { name: "Discard" })).toBeDefined();
  });

  it("falls back to no problems when validation fails, and discards", async () => {
    serve({ ...baseRoutes, "POST /api/flow/validate": () => new Response("", { status: 500, statusText: "Boom" }) });
    render(<FlowPage />);
    await screen.findByText("Delivery flow");
    edit();
    fireEvent.change(screen.getByLabelText(/Attempts after guidance/), { target: { value: "9" } });
    expect(asInput(screen.getByLabelText(/Attempts after guidance/)).value).toBe("9");
    await waitFor(() => { expect(screen.getByText("The draft is valid and can be activated.")).toBeDefined(); }, { timeout: 3000 });
    fireEvent.click(screen.getByRole("button", { name: "Discard" }));
    expect(screen.getByRole("button", { name: "Edit as new version" })).toBeDefined();
  });

  it("edits, moves, and removes stages in a draft", async () => {
    serve({ ...baseRoutes, "POST /api/flow/validate": () => [] });
    render(<FlowPage />);
    await screen.findByText("Delivery flow");
    edit();
    expect(screen.getByText(/^backend: /)).toBeDefined();
    fireEvent.click(screen.getAllByRole("button", { name: "Move down" })[0] as HTMLElement);
    expect(asInput(screen.getByLabelText("Name of stage 1")).value).toBe("Design");
    fireEvent.click(screen.getAllByRole("button", { name: "Move up" })[1] as HTMLElement);
    expect(asInput(screen.getByLabelText("Name of stage 1")).value).toBe("Analyze");
    fireEvent.click(screen.getAllByRole("button", { name: "Remove" })[2] as HTMLElement);
    expect(screen.queryByLabelText("Name of stage 3")).toBeNull();
  });
});

describe("StageEditor", () => {
  const stages = [stage(1, "analyze"), stage(2, "design", { reworkTargets: ["analyze"], gateAfter: "sign-off" })];
  const setup = (index: number, change: Partial<StageDefinition> = {}) => {
    const handlers = { onChange: vi.fn(), onMove: vi.fn(), onRemove: vi.fn() };
    const subject = { ...(stages[index] as StageDefinition), ...change };
    render(<StageEditor stage={subject} index={index} stages={stages} roles={["dev", "qa"]} ownerOf={(role) => `Owner ${role}`} {...handlers} />);
    return handlers;
  };

  it("emits changes for every field", () => {
    const h = setup(1);
    fireEvent.change(screen.getByLabelText("Name of stage 2"), { target: { value: "Plan" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ name: "Plan" });
    fireEvent.change(screen.getByLabelText("Key of stage 2"), { target: { value: "plan" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ key: "plan" });
    fireEvent.change(screen.getByDisplayValue("Owner dev"), { target: { value: "qa" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ ownerRole: "qa" });
    fireEvent.change(screen.getByDisplayValue("Owner dev"), { target: { value: "" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ ownerRole: null });
    fireEvent.change(screen.getByDisplayValue("Analysis"), { target: { value: "Review" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ outputKind: "Review" });
    fireEvent.change(screen.getByPlaceholderText("none"), { target: { value: " " } });
    expect(h.onChange).toHaveBeenLastCalledWith({ gateAfter: null });
    fireEvent.change(screen.getByPlaceholderText("none"), { target: { value: "ok" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ gateAfter: "ok" });
    fireEvent.click(screen.getByLabelText("Uses the working copy"));
    expect(h.onChange).toHaveBeenLastCalledWith({ needsWorkspace: true });
    fireEvent.click(screen.getByLabelText("Analyze"));
    expect(h.onChange).toHaveBeenLastCalledWith({ reworkTargets: [] });
    fireEvent.change(screen.getByLabelText("Goal"), { target: { value: "new goal" } });
    expect(h.onChange).toHaveBeenLastCalledWith({ goal: "new goal" });
    fireEvent.click(screen.getByRole("button", { name: "Move up" }));
    expect(h.onMove).toHaveBeenCalledWith(-1);
    fireEvent.click(screen.getByRole("button", { name: "Remove" }));
    expect(h.onRemove).toHaveBeenCalled();
  });

  it("adds a rework target and disables moves at the edges", () => {
    const h = setup(1, { reworkTargets: [] });
    fireEvent.click(screen.getByLabelText("Analyze"));
    expect(h.onChange).toHaveBeenLastCalledWith({ reworkTargets: ["analyze"] });
    expect(asButton(screen.getByRole("button", { name: "Move down" })).disabled).toBe(true);
    cleanup();
    setup(0);
    expect(asButton(screen.getByRole("button", { name: "Move up" })).disabled).toBe(true);
    expect(screen.queryByText("May send work back to:")).toBeNull();
  });

  it("shows assignments instead of an owner picker", () => {
    setup(0, { ownerRole: null, assignments: { backend: "dev" } });
    expect(screen.getByText("backend: Owner dev")).toBeDefined();
  });
});
