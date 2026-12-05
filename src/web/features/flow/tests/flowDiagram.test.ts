import { describe, expect, it } from "vitest";
import type { StageDefinition } from "../../../engine-client/types";
import { layoutFlow, linksFor, routeReworks, stageOwners } from "../state/flowDiagram";
import type { DiagramBox, ReworkRoute } from "../state/flowDiagram";

function stage(number: number, key: string, change: Partial<StageDefinition> = {}): StageDefinition {
  return {
    number, key, name: key.charAt(0).toUpperCase() + key.slice(1), label: key, ownerRole: "owner", assignments: {},
    outputKind: "Analysis", goal: "", purpose: "", expectedOutput: "", needsWorkspace: false, gateAfter: null, reworkTargets: [],
    ...change,
  };
}

const ownerOf = (role: string) => role.toUpperCase();

const stages = [
  stage(1, "analyze"),
  stage(2, "design", { gateAfter: "design-approval", reworkTargets: ["analyze"] }),
  stage(3, "implement", { ownerRole: null, assignments: { backend: "api", frontend: "ui" }, reworkTargets: ["analyze", "design"] }),
];

const sdlc = [
  stage(1, "analyze"),
  stage(2, "design", { gateAfter: "design-approval", reworkTargets: ["analyze"] }),
  stage(3, "implement", { reworkTargets: ["analyze", "design"] }),
  stage(4, "verify", { reworkTargets: ["analyze", "design", "implement"] }),
  stage(5, "feedback", { reworkTargets: ["analyze", "design", "implement"] }),
];

const right = (box: DiagramBox | undefined) => (box ? box.x + box.width : Number.NaN);
const middle = (box: DiagramBox | undefined) => (box ? box.x + box.width / 2 : Number.NaN);

function geometry(route: ReworkRoute) {
  const parts = route.path.split(" ");
  const lane = Number(parts[7]);
  const right = Number(parts[1]);
  const left = Number(parts[parts.length - 4]);
  return { lane, left, right };
}

describe("flow diagram layout", () => {
  it("places stages left to right with an arrow into each next slot and Done", () => {
    const layout = layoutFlow(stages, ownerOf);
    expect(layout.boxes.map((box) => `${String(box.number)} · ${box.name}`)).toEqual(["1 · Analyze", "2 · Design", "3 · Implement"]);
    expect(layout.boxes[1]?.x).toBeGreaterThan((layout.boxes[0]?.x ?? 0) + (layout.boxes[0]?.width ?? 0));
    expect(layout.arrows).toHaveLength(3);
    expect(layout.arrows[2]?.to).toBe(layout.done.x);
    expect(layout.width).toBeGreaterThan(layout.done.x + layout.done.width);
  });

  it("puts each approval gate on the connector it holds and adds the completion confirmation", () => {
    const layout = layoutFlow(stages, ownerOf);
    expect(layout.gates.map((gate) => gate.label)).toEqual(["Design approval", "Operator confirms"]);
    const gate = layout.gates[0];
    expect(gate?.x).toBeGreaterThan(right(layout.boxes[1]));
    expect(gate?.x).toBeLessThan(layout.boxes[2]?.x ?? Number.NaN);
    expect(gate?.y).toBe(layout.arrows[1]?.y);
  });

  it("gives connectors with a gate room for the gate label", () => {
    const layout = layoutFlow(stages, ownerOf);
    const length = (at: number) => (layout.arrows[at]?.to ?? 0) - (layout.arrows[at]?.from ?? 0);
    expect(length(1)).toBeGreaterThan(length(0));
    expect(layout.gates[0]?.labelWidth).toBeLessThan(length(1));
  });

  it("merges a last-stage gate with the completion confirmation", () => {
    const layout = layoutFlow([stage(1, "a"), stage(2, "b", { gateAfter: "sign-off" })], ownerOf);
    expect(layout.gates.map((gate) => gate.label)).toEqual(["Sign off and completion"]);
  });

  it("creates one rework link per target and ignores unknown, forward, or repeated targets", () => {
    const odd = [stage(1, "a", { reworkTargets: ["b", "missing"] }), stage(2, "b", { reworkTargets: ["a", "a"] })];
    expect(layoutFlow(odd, ownerOf).links.map((link) => link.id)).toEqual(["b->a"]);
    const layout = layoutFlow(stages, ownerOf);
    expect(layout.links.map((link) => link.id)).toEqual(["design->analyze", "implement->analyze", "implement->design"]);
  });

  it("records where each stage sends work back and where it receives rework from", () => {
    const [analyze, design, implement] = layoutFlow(stages, ownerOf).boxes;
    expect(implement?.sendsTo).toEqual(["analyze", "design"]);
    expect(design?.receivesFrom).toEqual(["implement"]);
    expect(analyze?.receivesFrom).toEqual(["design", "implement"]);
    expect(analyze?.sendsTo).toEqual([]);
  });

  it("lists every assigned agent with its area and sizes each card to its owners on one centre line", () => {
    expect(stageOwners(stages[2] as StageDefinition, ownerOf)).toEqual([{ agent: "API", area: "Backend" }, { agent: "UI", area: "Frontend" }]);
    expect(stageOwners(stages[0] as StageDefinition, ownerOf)).toEqual([{ agent: "OWNER", area: null }]);
    const layout = layoutFlow(stages, ownerOf);
    const [analyze, , implement] = layout.boxes;
    expect(implement?.height).toBeGreaterThan(analyze?.height ?? 0);
    const centres = new Set(layout.boxes.map((box) => box.y + box.height / 2));
    expect(centres.size).toBe(1);
  });

  it("exits rework on the left half of a card and enters on the right half", () => {
    const layout = layoutFlow(sdlc, ownerOf);
    const box = (key: string) => layout.boxes.find((candidate) => candidate.key === key);
    expect(layout.links.every((link) => link.out.x < middle(box(link.from)))).toBe(true);
    expect(layout.links.every((link) => link.into.x > middle(box(link.to)))).toBe(true);
  });

  it("routes nested rework links deeper so a longer link never crosses one it contains", () => {
    const layout = layoutFlow(sdlc, ownerOf);
    const routes = routeReworks(layout.links, layout.trackBottom).routes.map(geometry);
    const pairs = routes.flatMap((a) => routes.filter((b) => b !== a).map((b) => ({ a, b })));
    const nested = pairs.filter(({ a, b }) => a.left <= b.left && a.right >= b.right);
    expect(nested.length).toBeGreaterThan(0);
    expect(nested.every(({ a, b }) => a.lane > b.lane)).toBe(true);
    const sharing = pairs.filter(({ a, b }) => a.lane === b.lane);
    expect(sharing.every(({ a, b }) => a.right <= b.left || b.right <= a.left)).toBe(true);
  });

  it("packs adjacent links into one lane and keeps every path below the track", () => {
    const layout = layoutFlow(sdlc, ownerOf);
    const adjacent = layout.links.filter((link) => ["design->analyze", "implement->design", "verify->implement"].includes(link.id));
    const lanes = new Set(routeReworks(adjacent, layout.trackBottom).routes.map((route) => geometry(route).lane));
    expect(lanes.size).toBe(1);
    const all = routeReworks(layout.links, layout.trackBottom).routes;
    expect(all.every((route) => geometry(route).lane > layout.trackBottom)).toBe(true);
  });

  it("reserves room for any single stage's paths and grows only when every path is shown", () => {
    const layout = layoutFlow(sdlc, ownerOf);
    const bottoms = layout.boxes.map((box) => routeReworks(linksFor(layout.links, box.key), layout.trackBottom).bottom);
    expect(Math.max(...bottoms)).toBeLessThan(layout.height);
    expect(routeReworks(layout.links, layout.trackBottom).bottom).toBeLessThan(layout.fullHeight);
    expect(layout.fullHeight).toBeGreaterThan(layout.height);
    const plain = layoutFlow([stage(1, "a"), stage(2, "b")], ownerOf);
    expect(plain.links).toHaveLength(0);
    expect(plain.fullHeight).toBe(plain.height);
  });

  it("describes the order for assistive technology", () => {
    expect(layoutFlow(stages, ownerOf).summary).toBe("Analyze, then Design, then operator approval Design approval, then Implement, then operator confirms completion, then Done.");
  });
});
