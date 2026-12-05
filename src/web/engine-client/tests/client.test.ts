import { afterEach, describe, expect, it, vi } from "vitest";
import { engine, EngineError, newRequestId } from "../client";

function stub(response: Response | (() => Response)) {
  const fetchMock = vi.fn<typeof fetch>(() => Promise.resolve(typeof response === "function" ? response() : response));
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function lastRequest(fetchMock: ReturnType<typeof stub>) {
  const [url, init] = fetchMock.mock.lastCall as [string, RequestInit | undefined];
  return { url, method: init?.method ?? "GET", body: init?.body ? (JSON.parse(init.body as string) as Record<string, unknown>) : undefined };
}

afterEach(() => { vi.unstubAllGlobals(); });

describe("engine client reads", () => {
  const reads: [string, () => Promise<unknown>, string][] = [
    ["health", () => engine.health(), "/api/health"],
    ["doctor", () => engine.doctor(), "/api/doctor"],
    ["overview", () => engine.overview(), "/api/overview"],
    ["team", () => engine.team(), "/api/team"],
    ["pool", () => engine.pool(), "/api/pool"],
    ["standIn", () => engine.standIn("run 1"), "/api/standin/answers?runId=run%201"],
    ["selections", () => engine.selections("r/1"), "/api/runs/r%2F1/selections"],
    ["flow", () => engine.flow(), "/api/flow"],
    ["connections", () => engine.connections(), "/api/connections"],
    ["sprints", () => engine.sprints(), "/api/work/sprints"],
    ["refinements", () => engine.refinements("A-1"), "/api/work/refinements/A-1"],
    ["growthSignals", () => engine.growthSignals(), "/api/growth/signals"],
    ["proposals", () => engine.proposals(), "/api/growth/proposals"],
    ["skills", () => engine.skills(), "/api/skills"],
    ["skillHistory", () => engine.skillHistory("a b"), "/api/skills/a%20b/history"],
    ["runs", () => engine.runs(), "/api/runs"],
    ["run", () => engine.run("r1"), "/api/runs/r1"],
    ["timeline", () => engine.timeline("r1"), "/api/runs/r1/timeline?after=0"],
    ["timeline after", () => engine.timeline("r1", 7), "/api/runs/r1/timeline?after=7"],
    ["evidence", () => engine.evidence("r1"), "/api/runs/r1/evidence"],
    ["reports", () => engine.reports("r1"), "/api/runs/r1/reports"],
    ["usage", () => engine.usage("r1"), "/api/runs/r1/usage"],
    ["knowledge", () => engine.knowledge("a&b"), "/api/knowledge?q=a%26b"],
  ];

  it.each(reads)("%s requests the expected path", async (_name, call, path) => {
    const fetchMock = stub(() => Response.json({ ok: true }));
    await call();
    expect(lastRequest(fetchMock)).toMatchObject({ url: path, method: "GET" });
  });

  it("returns the sprint board value", async () => {
    stub(Response.json({ value: { key: "S1" } }));
    expect(await engine.sprintBoard("S 1")).toEqual({ key: "S1" });
  });

  it("raises an EngineError for a failed read", async () => {
    stub(new Response("nope", { status: 503, statusText: "Unavailable" }));
    await expect(engine.health()).rejects.toMatchObject({ status: 503, message: "503 Unavailable for /api/health" });
    await expect(engine.health()).rejects.toBeInstanceOf(EngineError);
  });
});

describe("engine client writes", () => {
  const writes: [string, () => Promise<unknown>, string, string, Record<string, unknown>][] = [
    ["saveTeam", () => engine.saveTeam(2, [], "n", "id"), "PUT", "/api/team", { requestId: "id", expectedVersion: 2, notes: "n", agents: [] }],
    ["savePool", () => engine.savePool(3, [], [], "id"), "PUT", "/api/pool", { requestId: "id", expectedVersion: 3, catalog: { providers: [], tiers: [] } }],
    ["activateFlow", () => engine.activateFlow(1, { stages: [] } as never, "n", "id"), "PUT", "/api/flow", { requestId: "id", expectedRevision: 1, notes: "n" }],
    ["rollbackFlow", () => engine.rollbackFlow(4, 2, "id"), "POST", "/api/flow/rollback", { requestId: "id", expectedRevision: 4, toRevision: 2, notes: null }],
    ["saveDomainRules", () => engine.saveDomainRules(1, [], "n", "id"), "PUT", "/api/connections/rules", { requestId: "id", expectedVersion: 1, notes: "n", domains: [] }],
    ["refine", () => engine.refine("jira", ["A-1"], "m", "high", "id"), "POST", "/api/work/refinements", { requestId: "id", source: "jira", issueKeys: ["A-1"], model: "m", effort: "high" }],
    ["refine defaults", () => engine.refine("jira", [], undefined, undefined, "id"), "POST", "/api/work/refinements", { model: null, effort: null }],
    ["saveDropPlan", () => engine.saveDropPlan("S 1", 5, [], "id"), "PUT", "/api/work/drop-plans/S%201", { requestId: "id", expectedRevision: 5, entries: [] }],
    ["createProposal", () => engine.createProposal("skill", "t", "title", "ev", {}, null, "id"), "POST", "/api/growth/proposals", { requestId: "id", targetId: "t", title: "title", evidence: "ev", signalKey: null, rubric: null }],
    ["proposalAction", () => engine.proposalAction("p/1", "approve", 3, undefined, "id"), "POST", "/api/growth/proposals/p%2F1/approve", { expectedRevision: 3, note: null }],
    ["proposalAction note", () => engine.proposalAction("p1", "reject", 3, "why", "id"), "POST", "/api/growth/proposals/p1/reject", { note: "why" }],
    ["saveSkill", () => engine.saveSkill("s 1", 2, "text", "n", "id"), "PUT", "/api/skills/s%201", { skillId: "s 1", expectedVersion: 2, instructions: "text", notes: "n" }],
    ["rollbackSkill", () => engine.rollbackSkill("s1", 4, 2, "id"), "POST", "/api/skills/s1/rollback", { expectedVersion: 4, toVersion: 2, notes: null }],
    ["startRun", () => engine.startRun("jira", "A-1", "id"), "POST", "/api/runs", { source: "jira", key: "A-1", requestId: "id" }],
    ["control", () => engine.control("r1", 9, { kind: "pause" } as never, "id"), "POST", "/api/runs/r1/controls", { kind: "pause", expectedRevision: 9, requestId: "id" }],
  ];

  it.each(writes)("%s sends the expected request", async (_name, call, method, path, body) => {
    const fetchMock = stub(() => Response.json({ succeeded: true }));
    await call();
    const request = lastRequest(fetchMock);
    expect(request).toMatchObject({ url: path, method });
    expect(request.body).toMatchObject(body);
  });

  it("posts and returns json for probes and validation", async () => {
    const fetchMock = stub(() => Response.json([{ provider: "x" }]));
    expect(await engine.probeQuota()).toEqual([{ provider: "x" }]);
    expect(lastRequest(fetchMock).body).toEqual({ provider: null });
    await engine.probeQuota("codex");
    expect(lastRequest(fetchMock).body).toEqual({ provider: "codex" });
    await engine.validateFlow({ stages: [] } as never);
    expect(lastRequest(fetchMock).url).toBe("/api/flow/validate");
    await engine.probeConnection("a b");
    expect(lastRequest(fetchMock).url).toBe("/api/connections/a%20b/probe");
    await engine.previewRoute("repo", "text");
    expect(lastRequest(fetchMock)).toMatchObject({ url: "/api/connections/route", body: { repositoryKey: "repo", paths: [], text: "text" } });
    await engine.openWorkspace("r1", "vscode");
    expect(lastRequest(fetchMock)).toMatchObject({ url: "/api/runs/r1/open-workspace", body: { target: "vscode" } });
  });

  it("raises an EngineError when a post is rejected", async () => {
    stub(new Response("", { status: 500, statusText: "Boom" }));
    await expect(engine.probeQuota()).rejects.toMatchObject({ status: 500 });
  });

  it("falls back to an unavailable result when a save or command has no json body", async () => {
    stub(new Response("not json", { status: 502, statusText: "Bad Gateway" }));
    expect(await engine.saveTeam(1, [], "")).toMatchObject({ succeeded: false, error: "Unavailable", message: "502 Bad Gateway", problems: [] });
    expect(await engine.startRun("jira", "A-1")).toMatchObject({ succeeded: false, error: "Unavailable", message: "502 Bad Gateway" });
  });

  it("generates request ids when none are supplied", async () => {
    const fetchMock = stub(() => Response.json({ succeeded: true }));
    await engine.saveSkill("s", 1, "i", "n");
    expect(typeof lastRequest(fetchMock).body?.requestId).toBe("string");
    expect(newRequestId()).not.toBe(newRequestId());
  });
});
