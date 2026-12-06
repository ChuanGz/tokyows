import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { EvidenceList } from "../components/EvidenceList";
import { ExchangeList } from "../components/ExchangeList";
import { PermissionsPanel } from "../components/PermissionsPanel";
import { ReportsPanel } from "../components/ReportsPanel";
import { StageProgress } from "../components/StageProgress";
import { StandInList } from "../components/StandInList";
import { TimelineView } from "../components/TimelineView";
import { UsagePanel } from "../components/UsagePanel";

function serve(body: unknown, status = 200) {
  vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(status === 200 ? Response.json(body) : new Response("", { status, statusText: "Broken" }))));
}

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const totals = { calls: 3, inputTokens: 1200, outputTokens: 800, cacheReadTokens: 50, costUsd: 0.42, durationMs: 65000, tokensPartial: false, costPartial: false };

describe("UsagePanel", () => {
  it("shows totals and tables", async () => {
    serve({ total: totals, byAgent: [{ key: "ada", totals }], byStage: [{ key: "plan_review", totals }] });
    render(<UsagePanel runId="r1" />);
    expect(await screen.findByText("Model calls")).toBeDefined();
    expect(screen.getByText("Table")).toBeDefined();
    expect(screen.queryByText(/lower bounds/)).toBeNull();
  });

  it("marks partial figures", async () => {
    const partial = { ...totals, tokensPartial: true, costPartial: true };
    serve({ total: partial, byAgent: [{ key: "ada", totals: partial }], byStage: [] });
    render(<UsagePanel runId="r1" />);
    expect(await screen.findByText(/lower bounds/)).toBeDefined();
  });

  it("handles empty and failing responses", async () => {
    serve({ total: { ...totals, calls: 0 }, byAgent: [], byStage: [] });
    render(<UsagePanel runId="r1" />);
    expect(await screen.findByText("No model calls yet.")).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<UsagePanel runId="r1" />);
    expect(await screen.findByText(/500 Broken/)).toBeDefined();
  });
});

describe("StandInList", () => {
  const answer = {
    id: "a1", subjectKind: "question", status: "Applied", confidence: "high", needsOperator: true, direction: "Go ahead",
    choice: "A", rationale: "because", sources: ["x", "y"], operatorQuestion: "ok?", outcome: "done", error: null,
    createdAt: "2026-01-01T00:00:00Z", answeredAt: null,
  };

  it("lists answers with their facts", async () => {
    serve({ enabled: true, label: "Stand-in", answers: [answer, { ...answer, id: "a2", status: "Failed", confidence: null, needsOperator: false, error: "bad", outcome: null, answeredAt: "2026-01-01T00:01:00Z" }] });
    render(<StandInList runId="r1" />);
    expect(await screen.findByText("Needs operator review")).toBeDefined();
    expect(screen.getByText("high confidence")).toBeDefined();
    expect(screen.getAllByText("x, y")).toHaveLength(2);
    expect(screen.getByText("bad")).toBeDefined();
  });

  it("explains the off and silent states", async () => {
    serve({ enabled: false, label: "Stand-in", answers: [] });
    render(<StandInList runId="r1" />);
    expect(await screen.findByText("The operator stand-in is off.")).toBeDefined();
    cleanup();
    serve({ enabled: true, label: "Stand-in", answers: [] });
    render(<StandInList runId="r1" />);
    expect(await screen.findByText(/has not answered anything/)).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<StandInList runId="r1" />);
    expect(await screen.findByText(/500 Broken/)).toBeDefined();
  });
});

describe("PermissionsPanel", () => {
  const request = {
    id: "perm_1", runId: "r1", attemptId: "att_1", roleKey: "backend-engineer", agentLabel: "Backend Engineer", kind: "command", value: "dotnet add package Polly",
    reason: "Needs Polly.", scope: "run", status: "Pending", requestedBy: "Backend Engineer", requestedAt: "2026-01-01T00:00:00Z",
    decidedBy: null, decidedAt: null, decisionNote: null, revokedBy: null, revokedAt: null, revokeReason: null,
  };

  it("lets the operator grant a pending request for the project and revoke a grant", async () => {
    const granted = { ...request, id: "perm_2", value: "C:/shared/cache", kind: "directory", status: "Granted", scope: "project", decidedBy: "Operator", decisionNote: "ok" };
    const calls: { url: string; body: unknown }[] = [];
    vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
      if (init?.method === "POST") {
        calls.push({ url, body: JSON.parse(init.body as string) });
        return Promise.resolve(Response.json({ succeeded: true, permission: null, message: "Recorded.", error: null }));
      }
      return Promise.resolve(Response.json({ permissions: [request, granted] }));
    }));
    const onChanged = vi.fn();
    render(<PermissionsPanel runId="r1" onChanged={onChanged} />);

    fireEvent.click(await screen.findByText("Grant for the project"));
    expect(await screen.findByText("Recorded.")).toBeDefined();
    fireEvent.click(screen.getByText("Revoke"));
    await waitFor(() => { expect(calls).toHaveLength(2); });

    expect(calls[0]).toEqual({ url: "/api/permissions/perm_1/decide", body: { grant: true, scope: "project", value: null, note: null } });
    expect(calls[1]).toEqual({ url: "/api/permissions/perm_2/revoke", body: { reason: null } });
    expect(onChanged).toHaveBeenCalled();
    expect(screen.getByText("Decided by Operator: ok")).toBeDefined();
  });

  it("shows a refused change and the empty and failing states", async () => {
    vi.stubGlobal("fetch", vi.fn((_url: string, init?: RequestInit) =>
      Promise.resolve(init?.method === "POST"
        ? Response.json({ succeeded: false, permission: null, message: "Already decided.", error: "Conflict" }, { status: 409 })
        : Response.json({ permissions: [{ ...request, status: "Revoked", revokedBy: "Workflow Engine", revokeReason: "The run ended." }, request] }))));
    render(<PermissionsPanel runId="r1" onChanged={() => undefined} />);
    expect(await screen.findByText("Revoked by Workflow Engine: The run ended.")).toBeDefined();
    fireEvent.click(screen.getByText("Reject"));
    expect(await screen.findByText("Already decided.")).toBeDefined();
    cleanup();
    serve({ permissions: [] });
    render(<PermissionsPanel runId="r1" onChanged={() => undefined} />);
    expect(await screen.findByText(/No agent has asked/)).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<PermissionsPanel runId="r1" onChanged={() => undefined} />);
    expect(await screen.findByText(/500 Broken/)).toBeDefined();
  });
});

describe("EvidenceList", () => {
  it("lists evidence newest first", async () => {
    serve([
      { id: 1, kind: "Log", title: "First", stageKey: "plan", producer: "ada", createdAt: "2026-01-01T00:00:00Z", content: "one" },
      { id: 2, kind: "Diff", title: "Second", stageKey: "build", producer: "bob", createdAt: "2026-01-01T00:00:00Z", content: "two" },
    ]);
    render(<EvidenceList runId="r1" />);
    const titles = await screen.findAllByText(/First|Second/);
    expect(titles[0]?.textContent).toContain("Second");
  });

  it("covers empty and failing responses", async () => {
    serve([]);
    render(<EvidenceList runId="r1" />);
    expect(await screen.findByText("No evidence yet.")).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<EvidenceList runId="r1" />);
    expect(await screen.findByText(/500 Broken/)).toBeDefined();
  });
});

describe("ReportsPanel", () => {
  const reports = [
    { fileName: "A-1.md", stagePrefix: "A", content: "## Evidence\nfound", updatedAt: "2026-01-01T00:00:00Z" },
    { fileName: "D-1.md", stagePrefix: "D", content: "Clarification / Decision Needed", updatedAt: "2026-01-01T00:00:00Z" },
    { fileName: "D-2.md", stagePrefix: "D", content: "plain", updatedAt: "2026-01-01T00:00:00Z" },
  ];

  it("filters and selects reports", async () => {
    serve(reports);
    render(<ReportsPanel runId="r1" />);
    fireEvent.click(await screen.findByRole("button", { name: /D-2.md/ }));
    expect(screen.getAllByText("plain").length).toBeGreaterThan(0);
    fireEvent.change(screen.getByLabelText("Filter reports"), { target: { value: "decision" } });
    expect(screen.queryByRole("button", { name: /A-1.md/ })).toBeNull();
    fireEvent.change(screen.getByLabelText("Filter reports"), { target: { value: "zzz" } });
    expect(screen.getByText("No matching reports.")).toBeDefined();
    expect(screen.getByText("Select a report to inspect.")).toBeDefined();
  });

  it("covers empty and failing responses", async () => {
    serve([]);
    render(<ReportsPanel runId="r1" />);
    expect(await screen.findByText(/No Analyze/)).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<ReportsPanel runId="r1" />);
    expect(await screen.findByText(/500 Broken/)).toBeDefined();
  });
});

describe("ExchangeList", () => {
  it("renders handoffs and questions", () => {
    const handoff = { id: 1, senderLabel: "Ada", recipientLabel: "Bob", fromStage: "plan", toStage: "build", createdAt: "2026-01-01T00:00:00Z", goal: "g", context: "c", expectedOutput: "e", openQuestions: ["q1", "q2"] };
    const questions = [
      { id: 1, fromLabel: "Ada", toLabel: null, toRole: "reviewer", status: "Answered", question: "why?", answer: "so", blocker: null },
      { id: 2, fromLabel: "Bob", toLabel: "Cy", toRole: "dev", status: "Unresolved", question: "how?", answer: null, blocker: "waiting" },
      { id: 3, fromLabel: "Cy", toLabel: "Di", toRole: "dev", status: "Open", question: "when?", answer: null, blocker: null },
    ];
    render(<ExchangeList handoffs={[handoff, { ...handoff, id: 2, openQuestions: [] }] as never} questions={questions as never} />);
    expect(screen.getByText("q1 · q2")).toBeDefined();
    expect(screen.getByText("Answer: so")).toBeDefined();
    expect(screen.getByText("Why it stays open: waiting")).toBeDefined();
  });

  it("renders empty states", () => {
    render(<ExchangeList handoffs={[]} questions={[]} />);
    expect(screen.getByText("No handoffs yet.")).toBeDefined();
    expect(screen.getByText("No Agent has asked a teammate anything.")).toBeDefined();
  });
});

describe("StageProgress", () => {
  const stages = [
    { key: "a", name: "Analyze", number: 1, gateAfter: false },
    { key: "b", name: "Build", number: 2, gateAfter: true },
    { key: "c", name: "Check", number: 3, gateAfter: false },
  ] as never;
  const attempts = [{ stageKey: "b", round: 1 }, { stageKey: "b", round: 2 }] as never;

  it("marks past, current and ahead stages", () => {
    render(<StageProgress stages={stages} run={{ stageKey: "b", state: "Running" } as never} attempts={attempts} />);
    expect(screen.getByText("· 2 rounds")).toBeDefined();
    expect(screen.getByText("· your approval")).toBeDefined();
    expect(document.querySelector(".progress-current")).not.toBeNull();
    expect(document.querySelector(".progress-past")).not.toBeNull();
  });

  it("marks everything past when done", () => {
    render(<StageProgress stages={stages} run={{ stageKey: "c", state: "Done" } as never} attempts={[]} />);
    expect(document.querySelectorAll(".progress-past").length).toBe(4);
  });
});

describe("TimelineView", () => {
  const entry = (seq: number, category: string) => ({ seq, category, at: "2026-01-01T00:00:00Z", actor: "ada", summary: `entry ${String(seq)}`, details: { n: seq } });

  it("shows entries and filters by category", async () => {
    serve([entry(1, "Run"), entry(2, "Alert")]);
    render(<TimelineView runId="r1" />);
    expect(await screen.findByText("entry 2")).toBeDefined();
    fireEvent.click(screen.getByLabelText("Alert"));
    expect(screen.queryByText("entry 2")).toBeNull();
    fireEvent.click(screen.getByLabelText("Alert"));
    expect(screen.getByText("entry 2")).toBeDefined();
  });

  it("shows the empty state and recovers from a failed refresh", async () => {
    serve([]);
    render(<TimelineView runId="r1" />);
    expect(await screen.findByText("No history yet.")).toBeDefined();
    cleanup();
    serve({}, 500);
    render(<TimelineView runId="r1" />);
    await waitFor(() => { expect(screen.getByText(/Timeline refresh failed/)).toBeDefined(); });
  });
});
