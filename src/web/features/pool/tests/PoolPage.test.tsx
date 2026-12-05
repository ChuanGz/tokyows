import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PoolPage } from "../pages/PoolPage";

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

const asButton = (node: HTMLElement) => node as HTMLButtonElement;

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const quotaWindow = (usedPercent: number | null, resetsAt: string | null = null) => ({ usedPercent, resetsAt });
const poolView = {
  current: {
    version: 3,
    actor: "ann",
    catalog: {
      providers: [
        { name: "claude", enabled: true, models: ["opus", "sonnet"], efforts: ["high", "low"] },
        { name: "codex", enabled: false, models: ["gpt"], efforts: ["high"] },
        { name: "gemini", enabled: true, models: ["pro"], efforts: ["high"] },
      ],
      tiers: [{ key: "T1", candidates: [{ provider: "claude", model: "sonnet", effort: "low", quotaScope: "acct" }] }],
    },
  },
  status: [
    { provider: "claude", available: true, reason: null },
    { provider: "codex", available: false, reason: "not installed" },
  ],
  quotas: [
    { provider: "claude", provenance: "Reported", fiveHour: quotaWindow(80, "2020-01-01T10:00:00Z"), weekly: quotaWindow(95), detail: null },
    { provider: "codex", provenance: "Unavailable", fiveHour: null, weekly: null, detail: "no quota api" },
    { provider: "gemini", provenance: "Reported", fiveHour: quotaWindow(10), weekly: quotaWindow(null) },
  ],
};

const okResult = { succeeded: true, value: null, message: "Saved pool 4.", error: null, problems: [] };

describe("PoolPage", () => {
  it("shows loading then providers, status, quota, and tiers", async () => {
    serve({ "GET /api/pool": () => poolView });
    render(<PoolPage />);
    expect(screen.getByText("Loading…")).toBeDefined();
    expect(await screen.findByLabelText("Models for claude")).toBeDefined();
    expect(screen.getByText(/Version 3, saved by ann/)).toBeDefined();
    expect(screen.getByText("Ready")).toBeDefined();
    expect(screen.getByText("Not installed")).toBeDefined();
    expect(screen.getAllByText("Unavailable").length).toBeGreaterThan(0);
    expect(screen.getByText(/80% used · resets/)).toBeDefined();
    expect(screen.getByText("95% used")).toBeDefined();
    expect(screen.getByText("Usage not reported")).toBeDefined();
    expect(screen.getByText("—")).toBeDefined();
    expect(screen.getByText("Disabled")).toBeDefined();
    expect((screen.getAllByPlaceholderText(/provider \/ model/)[0] as HTMLTextAreaElement).value).toBe("claude / sonnet / low @ acct");
    expect(screen.getAllByPlaceholderText(/provider \/ model/)).toHaveLength(4);
  });

  it("shows a load failure", async () => {
    serve({});
    render(<PoolPage />);
    expect(await screen.findByText(/404 Missing/)).toBeDefined();
  });

  it("validates provider edits", async () => {
    serve({ "GET /api/pool": () => poolView });
    render(<PoolPage />);
    const models = await screen.findByLabelText("Models for claude");
    const save = asButton(screen.getByRole("button", { name: "Save new version" }));
    expect(save.disabled).toBe(true);

    fireEvent.change(models, { target: { value: "" } });
    expect(await screen.findByText("Provider 'claude' is enabled but lists no model.")).toBeDefined();
    expect(save.disabled).toBe(true);
    fireEvent.change(models, { target: { value: "opus, sonnet" } });
    fireEvent.change(screen.getByLabelText("Effort levels for claude"), { target: { value: "" } });
    expect(await screen.findByText("Provider 'claude' is enabled but lists no effort level.")).toBeDefined();
    fireEvent.change(screen.getByLabelText("Effort levels for claude"), { target: { value: "high, low" } });
    expect(save.disabled).toBe(true);

    for (const box of screen.getAllByRole("checkbox")) if ((box as HTMLInputElement).checked) fireEvent.click(box);
    expect(await screen.findByText("Enable at least one provider.")).toBeDefined();
    fireEvent.click(screen.getAllByRole("checkbox")[1] as HTMLElement);
    expect(screen.queryByText("Enable at least one provider.")).toBeNull();
    expect(screen.getAllByText("Enabled").length).toBeGreaterThan(0);
  });

  it("validates tier lines", async () => {
    serve({ "GET /api/pool": () => poolView });
    render(<PoolPage />);
    await screen.findByLabelText("Models for claude");
    const tiers = screen.getAllByPlaceholderText(/provider \/ model/);
    fireEvent.change(tiers[1] as HTMLElement, { target: { value: "bad line" } });
    expect(await screen.findByText(/must read "provider \/ model \/ effort"/)).toBeDefined();
    fireEvent.change(tiers[1] as HTMLElement, { target: { value: "codex / gpt / high" } });
    expect(await screen.findByText("T2: provider 'codex' is not enabled in the pool.")).toBeDefined();
    fireEvent.change(tiers[1] as HTMLElement, { target: { value: "claude / nope / high" } });
    expect(await screen.findByText("T2: model 'nope' is not listed for 'claude'.")).toBeDefined();
    fireEvent.change(tiers[1] as HTMLElement, { target: { value: "claude / opus / max" } });
    expect(await screen.findByText("T2: effort 'max' is not listed for 'claude'.")).toBeDefined();
    fireEvent.change(tiers[1] as HTMLElement, { target: { value: "claude / opus / high" } });
    expect(asButton(screen.getByRole("button", { name: "Save new version" })).disabled).toBe(false);
  });

  it("saves a valid edit and refreshes", async () => {
    const calls = serve({ "GET /api/pool": () => poolView, "PUT /api/pool": () => okResult });
    render(<PoolPage />);
    fireEvent.change(await screen.findByLabelText("Models for claude"), { target: { value: "sonnet, opus" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Saved pool 4.")).toBeDefined();
    const put = calls.find((call) => call.key === "PUT /api/pool");
    expect(put?.body).toMatchObject({ expectedVersion: 3 });
    expect(calls.filter((call) => call.key === "GET /api/pool").length).toBeGreaterThan(1);
  });

  it("reports conflict and failure results", async () => {
    let outcome: unknown = { succeeded: false, value: null, message: "Pool moved.", error: "Conflict", problems: ["Reload"] };
    serve({ "GET /api/pool": () => poolView, "PUT /api/pool": () => outcome });
    render(<PoolPage />);
    fireEvent.change(await screen.findByLabelText("Models for claude"), { target: { value: "sonnet, opus" } });
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Pool moved.", { exact: false })).toBeDefined();
    expect(screen.getByText("Reload")).toBeDefined();
    outcome = { succeeded: false, value: null, message: "Refused.", error: "Invalid", problems: [] };
    fireEvent.click(screen.getByRole("button", { name: "Save new version" }));
    expect(await screen.findByText("Refused.")).toBeDefined();
  });

  it("reads quota for all providers and for one", async () => {
    const calls = serve({
      "GET /api/pool": () => poolView,
      "POST /api/pool/probe-quota": (body) =>
        (body as { provider: string | null }).provider === null
          ? [{ provider: "claude", provenance: "Reported", fiveHour: quotaWindow(10), weekly: quotaWindow(20), detail: null }]
          : [{ provider: "gemini", provenance: "Reported", fiveHour: quotaWindow(30), weekly: quotaWindow(40), detail: null }],
    });
    render(<PoolPage />);
    await screen.findByLabelText("Models for claude");
    fireEvent.click(screen.getByRole("button", { name: "Read quota" }));
    expect(await screen.findByText("10% used")).toBeDefined();
    expect(screen.getByText("20% used")).toBeDefined();
    fireEvent.click(screen.getAllByRole("button", { name: "Read now" })[2] as HTMLElement);
    expect(await screen.findByText("30% used")).toBeDefined();
    const probes = calls.filter((call) => call.key === "POST /api/pool/probe-quota");
    expect(probes.map((call) => call.body)).toEqual([{ provider: null }, { provider: "gemini" }]);
  });
});
