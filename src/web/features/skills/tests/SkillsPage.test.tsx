import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { SkillsPage } from "../pages/SkillsPage";

const version = (n: number, extra = {}) => ({ skillId: "review", version: n, createdAt: "2026-01-01T00:00:00Z", actor: "sam", notes: n === 1 ? null : "tweak", instructions: `v${String(n)} text`, rolledBackFrom: null, ...extra });
const entries = [{ skill: version(2), usedBy: ["ada"] }, { skill: version(1, { skillId: "other" }), usedBy: [] }];

function serve(save: () => Response = () => Response.json({ succeeded: true, message: "Saved.", problems: [] })) {
  const calls: { url: string; method: string; body?: Record<string, unknown> | undefined }[] = [];
  vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
    calls.push({ url, method: init?.method ?? "GET", body: init?.body ? (JSON.parse(init.body as string) as Record<string, unknown>) : undefined });
    if (url === "/api/skills") return Promise.resolve(Response.json(entries));
    if (url.endsWith("/history")) return Promise.resolve(Response.json([version(2), version(1, { rolledBackFrom: 1 })]));
    return Promise.resolve(save());
  }));
  return calls;
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("SkillsPage", () => {
  it("edits and saves a new version, then rolls back", async () => {
    const calls = serve();
    render(<SkillsPage />);
    fireEvent.click(await screen.findByText("review"));
    expect(await screen.findByText("review · version 2")).toBeDefined();
    const save = screen.getByRole<HTMLButtonElement>("button", { name: "Save new version" });
    expect(save.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText("Instructions (Markdown)"), { target: { value: "changed" } });
    fireEvent.change(screen.getByLabelText("Version notes"), { target: { value: "why" } });
    fireEvent.click(save);
    expect(await screen.findByText("Saved.")).toBeDefined();
    expect(calls.find((call) => call.method === "PUT")?.body).toMatchObject({ skillId: "review", expectedVersion: 2, instructions: "changed", notes: "why" });
    fireEvent.click(await screen.findByRole("button", { name: "Roll back to this" }));
    await waitFor(() => { expect(calls.find((call) => call.url.endsWith("/rollback"))?.body).toMatchObject({ expectedVersion: 2, toVersion: 1 }); });
  });

  it("creates a new skill and rejects duplicates", async () => {
    const calls = serve(() => Response.json({ succeeded: false, error: "Conflict", message: "Stale.", problems: ["p1"] }));
    render(<SkillsPage />);
    await screen.findByText("Select a skill");
    const input = screen.getByLabelText("New skill ID");
    fireEvent.change(input, { target: { value: "review" } });
    expect(screen.getByRole<HTMLButtonElement>("button", { name: "New skill" }).disabled).toBe(true);
    fireEvent.change(input, { target: { value: "fresh" } });
    fireEvent.click(screen.getByRole("button", { name: "New skill" }));
    expect(await screen.findByText("fresh (new)")).toBeDefined();
    fireEvent.change(screen.getByLabelText("Instructions (Markdown)"), { target: { value: "hello" } });
    fireEvent.click(screen.getByRole("button", { name: "Create" }));
    expect(await screen.findByText("Stale. p1")).toBeDefined();
    expect(calls.find((call) => call.method === "PUT")?.body).toMatchObject({ expectedVersion: 0 });
  });

  it("shows failures", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(new Response("", { status: 500, statusText: "Boom" }))));
    render(<SkillsPage />);
    expect(await screen.findByText(/500 Boom/)).toBeDefined();
  });
});
