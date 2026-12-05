import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { KnowledgePage } from "../pages/KnowledgePage";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

function search() {
  fireEvent.change(screen.getByLabelText("Search"), { target: { value: "goal" } });
  fireEvent.submit(screen.getByLabelText("Search").closest("form") as HTMLFormElement);
}

describe("KnowledgePage", () => {
  it("shows the Team Lead cards until something is typed", () => {
    render(<KnowledgePage />);
    expect(screen.getByText("Team Lead knowledge")).toBeDefined();
  });

  it("lists the lessons the team learned from runs", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json([
      {
        id: "l1", runId: "run 1", workLabel: "GOAL-3: Show progress", stageKey: "implement", kind: "correction", situation: "Aoi asked about NaN%",
        lesson: "Name every boundary case", reason: "The advice missed one case.", sourceId: "g1", recordedBy: "Operator", createdAt: "2026-01-01T00:00:00Z",
      },
    ]))));
    render(<KnowledgePage />);
    expect(await screen.findByText("Name every boundary case")).toBeDefined();
    expect(screen.getByText("Team Lead corrected")).toBeDefined();
    expect(screen.getByRole("link", { name: "GOAL-3: Show progress" }).getAttribute("href")).toBe("#/runs/run%201");
  });

  it("explains when there are no lessons yet or they cannot be loaded", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json([]))));
    render(<KnowledgePage />);
    expect(await screen.findByText(/No lessons yet/)).toBeDefined();
    cleanup();
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new Error("offline"))));
    render(<KnowledgePage />);
    expect(await screen.findByText("Lessons could not be loaded: offline")).toBeDefined();
  });

  it("ignores blank submissions", () => {
    const urls: string[] = [];
    vi.stubGlobal("fetch", vi.fn((url: string) => {
      urls.push(url);
      return Promise.resolve(Response.json([]));
    }));
    render(<KnowledgePage />);
    fireEvent.submit(screen.getByLabelText("Search").closest("form") as HTMLFormElement);
    expect(urls.filter((url) => url.includes("?q="))).toHaveLength(0);
  });

  it("lists hits and source failures", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json({
      query: "goal",
      hits: [
        { source: "jira", title: "With link", excerpt: "e1", url: "http://x", updated: "2026-01-01T00:00:00Z" },
        { source: "local", title: "No link", excerpt: "e2", url: null, updated: null },
      ],
      failures: [{ source: "confluence", kind: "Auth", message: "denied" }],
    }))));
    render(<KnowledgePage />);
    search();
    expect(await screen.findByText("2 results for “goal”")).toBeDefined();
    expect(screen.getByText(/confluence could not be searched/)).toBeDefined();
    expect(screen.getByRole("link", { name: "With link" })).toBeDefined();
    expect(screen.getByText("No link")).toBeDefined();
  });

  it("shows an empty result and errors", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json({ query: "goal", hits: [], failures: [] }))));
    render(<KnowledgePage />);
    search();
    expect(await screen.findByText("No results.")).toBeDefined();
    cleanup();
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new Error("offline"))));
    render(<KnowledgePage />);
    search();
    expect(await screen.findByText("offline")).toBeDefined();
  });
});
