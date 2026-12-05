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

  it("ignores blank submissions", () => {
    const fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
    render(<KnowledgePage />);
    fireEvent.submit(screen.getByLabelText("Search").closest("form") as HTMLFormElement);
    expect(fetchMock).not.toHaveBeenCalled();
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
