import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { mountOffice } from "./mountOffice";

const team = { agents: [{ id: "agent-1", name: "Kai", roleKey: "frontend-engineer", roleTitle: "Frontend Engineer", label: "Kai · Frontend Engineer" }] };
const overview = { stages: [], agents: [] };

beforeEach(() => {
  vi.stubGlobal("matchMedia", (query: string) => ({ matches: false, media: query }));
  vi.stubGlobal("fetch", vi.fn<typeof fetch>((input) => {
    const path = typeof input === "string" ? input : input instanceof URL ? input.pathname : input.url;
    return Promise.resolve(Response.json(path === "/api/team" ? team : overview));
  }));
});

afterEach(() => {
  vi.unstubAllGlobals();
});

it("lists agent status in text when WebGL 2 is unavailable", async () => {
  const root = document.createElement("div");
  const dispose = mountOffice(root);

  const roster = root.querySelector<HTMLUListElement>(".roster");
  await vi.waitFor(() => { expect(roster?.textContent).toContain("Kai · Frontend Engineer: Idle"); });
  expect(roster?.hidden).toBe(false);
  const banner = root.querySelector<HTMLElement>(".banner");
  expect(banner?.textContent).toContain("The 3D view is unavailable.");
  expect(root.querySelector<HTMLSelectElement>("#camera-mode")?.disabled).toBe(true);

  dispose();
  expect(root.childElementCount).toBe(0);
});
