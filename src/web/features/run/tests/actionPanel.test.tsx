import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ActionPanel } from "../components/ActionPanel";

const stages = [
  { key: "analyze", name: "Analyze", label: "Analyze", number: 1, gateAfter: false },
  { key: "design", name: "Design", label: "Design", number: 2, gateAfter: true },
  { key: "build", name: "Build", label: "Build", number: 3, gateAfter: false },
] as never;

function detailWith(patch: Record<string, unknown>) {
  return {
    run: { id: "r1", revision: 4, state: "Running" },
    decisions: [], gates: [], alerts: [], attempts: [], findings: [], handoffs: [], questions: [], guidance: [],
    ...patch,
  } as never;
}

function stubControl(result: Record<string, unknown> = { succeeded: true, message: "Saved." }) {
  const fetchMock = vi.fn<typeof fetch>(() => Promise.resolve(Response.json(result)));
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function sentBody(fetchMock: ReturnType<typeof stubControl>) {
  const init = fetchMock.mock.lastCall?.[1];
  return JSON.parse(init?.body as string) as Record<string, unknown>;
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("ActionPanel", () => {
  const decision = {
    id: "d1", status: "Pending", kind: "Business", question: "Ship it?", recommendation: "Yes", options: ["Yes", "No"],
    reason: "safe", consequence: "stall", waitingWork: "build", requestedBy: "ada", createdAt: "2026-01-01T00:00:00Z",
  };
  const gate = { id: "g1", status: "Open", gateKey: "design-approval", stageKey: "design", summary: "Design ready", openedAt: "2026-01-01T00:00:00Z" };
  const alert = {
    id: "a1", status: "Open", kind: "Loop", title: "Looping", parties: "ada, bob", rootStage: "build", evidence: "ev", impact: "slow",
    actionNeeded: "fix", occurrences: 3, updatedAt: "2026-01-01T00:00:00Z",
  };

  it("sends the recommended decision with a note", async () => {
    const fetchMock = stubControl();
    const onChanged = vi.fn();
    render(<ActionPanel detail={detailWith({ decisions: [decision] })} stages={stages} onChanged={onChanged} />);
    expect(screen.getByText("Business decision")).toBeDefined();
    fireEvent.change(screen.getByPlaceholderText("Note for the Agent (optional)"), { target: { value: "go" } });
    fireEvent.click(screen.getByRole("button", { name: "Decide" }));
    expect(await screen.findByText("Saved.")).toBeDefined();
    expect(sentBody(fetchMock)).toMatchObject({ action: "decide", targetId: "d1", choice: "Yes", note: "go", expectedRevision: 4 });
    expect(onChanged).toHaveBeenCalled();
  });

  it("accepts an own choice and blocks an empty one", async () => {
    const fetchMock = stubControl();
    render(<ActionPanel detail={detailWith({ decisions: [{ ...decision, kind: "LastingImpact" }] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.getByText("Lasting-impact decision")).toBeDefined();
    fireEvent.click(screen.getByLabelText("No"));
    fireEvent.click(screen.getByLabelText(/Other/));
    expect(screen.getByRole<HTMLButtonElement>("button", { name: "Decide" }).disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText("Your own choice"), { target: { value: " Later " } });
    fireEvent.click(screen.getByRole("button", { name: "Decide" }));
    await waitFor(() => { expect(sentBody(fetchMock)).toMatchObject({ choice: "Later" }); });
  });

  it("approves and rejects a gate", async () => {
    const fetchMock = stubControl({ succeeded: false, error: "Conflict", message: "Stale." });
    render(<ActionPanel detail={detailWith({ gates: [gate] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.getByText("Approve Design")).toBeDefined();
    const reject = screen.getByRole<HTMLButtonElement>("button", { name: "Reject" });
    expect(reject.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText("Reason (required to reject)"), { target: { value: "no" } });
    fireEvent.change(screen.getByLabelText("Send back to"), { target: { value: "analyze" } });
    fireEvent.click(reject);
    expect(await screen.findByText("Stale.")).toBeDefined();
    expect(sentBody(fetchMock)).toMatchObject({ action: "reject", targetId: "g1", note: "no", reworkTarget: "analyze" });
    fireEvent.click(screen.getByRole("button", { name: "Approve" }));
    await waitFor(() => { expect(sentBody(fetchMock)).toMatchObject({ action: "approve", note: "no" }); });
  });

  it("confirms completion gates", () => {
    stubControl();
    render(<ActionPanel detail={detailWith({ gates: [{ ...gate, gateKey: "completion-confirmation", stageKey: "unknown" }] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.getByText("Confirm completion")).toBeDefined();
    expect(screen.getByRole("button", { name: "Confirm Done" })).toBeDefined();
  });

  it("falls back to the stage key for unknown gate stages", () => {
    stubControl();
    render(<ActionPanel detail={detailWith({ gates: [{ ...gate, stageKey: "mystery" }] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.getByText("Approve mystery")).toBeDefined();
  });

  it("resumes a blocked run and resolves alerts", async () => {
    const fetchMock = stubControl({ succeeded: false, error: "Other", message: "Failed." });
    render(<ActionPanel detail={detailWith({ run: { id: "r1", revision: 4, state: "Blocked" }, alerts: [alert, { ...alert, id: "a2", occurrences: 1, rootStage: null }] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.getByText("3 times ·", { exact: false })).toBeDefined();
    fireEvent.change(screen.getByPlaceholderText("Direction for the Agent"), { target: { value: "try again" } });
    fireEvent.click(screen.getByRole("button", { name: "Resume run" }));
    expect(await screen.findByText("Failed.")).toBeDefined();
    expect(sentBody(fetchMock)).toMatchObject({ action: "resume", note: "try again" });
    fireEvent.change(screen.getAllByPlaceholderText("Note (optional)")[0] as HTMLElement, { target: { value: "done" } });
    fireEvent.click(screen.getAllByRole("button", { name: "Mark resolved" })[0] as HTMLButtonElement);
    await waitFor(() => { expect(sentBody(fetchMock)).toMatchObject({ action: "resolve-alert", targetId: "a1", note: "done" }); });
  });

  it("cancels only after a reason prompt", async () => {
    const fetchMock = stubControl();
    const prompt = vi.spyOn(window, "prompt");
    render(<ActionPanel detail={detailWith({})} stages={stages} onChanged={vi.fn()} />);
    prompt.mockReturnValueOnce(null);
    fireEvent.click(screen.getByRole("button", { name: "Cancel run" }));
    expect(fetchMock).not.toHaveBeenCalled();
    prompt.mockReturnValueOnce("");
    fireEvent.click(screen.getByRole("button", { name: "Cancel run" }));
    await waitFor(() => { expect(sentBody(fetchMock)).toMatchObject({ action: "cancel" }); });
    prompt.mockRestore();
  });

  it("offers no actions for a finished run", () => {
    render(<ActionPanel detail={detailWith({ run: { id: "r1", revision: 4, state: "Done" }, decisions: [decision] })} stages={stages} onChanged={vi.fn()} />);
    expect(screen.queryByRole("button")).toBeNull();
  });
});
