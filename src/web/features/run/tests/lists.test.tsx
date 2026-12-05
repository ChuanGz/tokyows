import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AttemptList } from "../components/AttemptList";
import { GuidanceList } from "../components/GuidanceList";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const fullResult = {
  criteria: ["Works"],
  criterionResults: [{ criterion: "Works", passed: true, evidence: "seen" }, { criterion: "Fast", passed: false, evidence: "slow" }],
  trace: [{ step: "Try", approach: "tool", blocker: "lock", diagnosis: "stale" }, { step: "Retry", approach: "again", blocker: null, diagnosis: null }],
  diagnosis: { known: true, cause: "stale lock", rootStageKey: "plan_review", unsure: "timing" },
  interfaceReference: "iface",
  output: "full output",
};

const attempt = {
  id: "t1", stageNumber: 2, stageName: "Design", area: "api", round: 2, agentLabel: "Ada", trigger: "rework_requested",
  note: "again", state: "Failed", summary: "Tried", result: fullResult, createdAt: "2026-01-01T00:00:00Z", startedAt: null, finishedAt: null,
};

describe("AttemptList", () => {
  it("shows an empty state", () => {
    render(<AttemptList attempts={[]} findings={[]} />);
    expect(screen.getByText("No attempts yet.")).toBeDefined();
  });

  it("renders the full detail of an attempt", () => {
    const findings = [
      { id: "f1", attemptId: "t1", text: "Bad", severity: "high", blocking: true, rootStage: "plan", disposition: "fix:now" },
      { id: "f2", attemptId: "t1", text: "Meh", severity: "low", blocking: false, rootStage: null, disposition: "ignore" },
      { id: "f3", attemptId: "other", text: "Elsewhere", severity: "low", blocking: false, rootStage: null, disposition: "ignore" },
    ];
    render(<AttemptList attempts={[attempt, { ...attempt, id: "t2", state: "Done", round: 1, area: null, note: null, summary: null, finishedAt: "2026-01-01T00:00:00Z" }] as never} findings={findings as never} />);
    expect(screen.getByText("Why: again")).toBeDefined();
    expect(screen.getAllByText("Acceptance criteria (1)").length).toBeGreaterThan(0);
    expect(screen.getAllByText("Pass").length).toBeGreaterThan(0);
    expect(screen.getAllByText("Fail").length).toBeGreaterThan(0);
    expect(screen.getAllByText("Blocking").length).toBeGreaterThan(0);
    expect(screen.queryByText("Elsewhere")).toBeNull();
    expect(screen.getAllByText(/stale lock/).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Unsure: timing/).length).toBeGreaterThan(0);
    expect(screen.getAllByText("full output").length).toBeGreaterThan(0);
    expect(screen.getAllByText("iface").length).toBeGreaterThan(0);
  });

  it("copes with sparse results", () => {
    const sparse = { criteria: [], criterionResults: [], trace: [], diagnosis: { known: false, cause: null, rootStageKey: null, unsure: null }, interfaceReference: null, output: "  " };
    render(<AttemptList attempts={[{ ...attempt, result: sparse }, { ...attempt, id: "t3", result: { ...sparse, trace: fullResult.trace } }] as never} findings={[]} />);
    expect(screen.getByText("The Agent could not say why.")).toBeDefined();
    expect(screen.queryByText("Full output")).toBeNull();
  });
});

describe("GuidanceList", () => {
  const request = {
    id: "g1", requesterLabel: "Ada", stageNumber: 2, stageName: "Design", trigger: "no-diagnosis", requestType: "Ideas", status: "Answered",
    goal: "goal", purpose: "why", question: "how?", proposal: "do x",
    diagnosis: { known: true, cause: "c", confident: "a", unsure: "b" },
    trace: [{ step: "S", approach: "A", blocker: "B", diagnosis: "D" }],
    reply: {
      understandingCheck: "ok", verdict: "Revise", options: [{ rank: 1, option: "Opt", rationale: "because" }], recommendedNextStep: "go", rationale: "r",
    },
    advisorLabel: "Lead", answeredAt: "2026-01-01T00:00:00Z", feedbackVerdict: null, feedbackBy: null, feedbackNote: null,
  };

  it("shows an empty state", () => {
    render(<GuidanceList guidance={[]} runId="r1" revision={1} onChanged={vi.fn()} />);
    expect(screen.getByText(/No Agent has asked the Team Lead/)).toBeDefined();
  });

  it("confirms and corrects advice", async () => {
    const fetchMock = vi.fn<typeof fetch>(() => Promise.resolve(Response.json({ succeeded: true, message: "Thanks." })));
    vi.stubGlobal("fetch", fetchMock);
    const onChanged = vi.fn();
    render(<GuidanceList guidance={[request] as never} runId="r1" revision={3} onChanged={onChanged} />);
    expect(screen.getByText("could not diagnose", { exact: false })).toBeDefined();
    expect(screen.getByText("Asks for ideas")).toBeDefined();
    expect(screen.getByText("Verdict:", { exact: false })).toBeDefined();
    const correct = screen.getByRole<HTMLButtonElement>("button", { name: "Correct" });
    expect(correct.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText(/right advice/), { target: { value: "better" } });
    fireEvent.click(correct);
    expect(await screen.findByText("Thanks.")).toBeDefined();
    expect(JSON.parse(fetchMock.mock.lastCall?.[1]?.body as string)).toMatchObject({ action: "advice-feedback", choice: "corrected", note: "better", expectedRevision: 3 });
    fireEvent.click(screen.getByRole("button", { name: "Confirm" }));
    await waitFor(() => { expect(JSON.parse(fetchMock.mock.lastCall?.[1]?.body as string)).toMatchObject({ choice: "confirmed" }); });
    expect(onChanged).toHaveBeenCalled();
  });

  it("shows recorded feedback and pending requests", () => {
    const pending = { ...request, id: "g2", status: "Pending", requestType: "Decision", trigger: "repeat", reply: null, proposal: null, diagnosis: null };
    const reviewed = { ...request, id: "g3", feedbackVerdict: "corrected", feedbackBy: "sam", feedbackNote: "use y", reply: { ...request.reply, understandingCheck: null, verdict: null, options: [] } };
    const confirmed = { ...request, id: "g4", status: "Unavailable", feedbackVerdict: "confirmed", feedbackBy: "sam", feedbackNote: null };
    render(<GuidanceList guidance={[pending, reviewed, confirmed] as never} runId="r1" revision={1} onChanged={vi.fn()} />);
    expect(screen.getByText("Asks for a decision on a proposal")).toBeDefined();
    expect(screen.getByText(/use y/)).toBeDefined();
    expect(screen.getAllByText(/by sam/)).toHaveLength(2);
    expect(screen.queryAllByText("Was the advice right?")).toHaveLength(0);
  });
});
