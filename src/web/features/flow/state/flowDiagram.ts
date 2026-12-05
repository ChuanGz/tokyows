import type { StageDefinition } from "../../../engine-client/types";
import { humanize } from "../../../ui/format";

export const CARD_WIDTH = 172;
const GAP = 44;
const GATE_GAP = 112;
const DONE_WIDTH = 84;
const DONE_HEIGHT = 40;
const MARGIN = 12;
const TOP = 12;
const CARD_PAD = 10;
const CARD_HEAD = 22;
const OWNERS_GAP = 6;
const OWNER_LINE = 18;
const AREA_LINE = 14;
const GATE_LABEL_OFFSET = 18;
const GATE_LABEL_HEIGHT = 32;
const LANE_BASE = 18;
const LANE_STEP = 12;
const PORT_STEP = 14;
const PORT_INSET = 16;
const CORNER = 6;
const FOOT = 10;

export interface StageOwner {
  agent: string;
  area: string | null;
}

export interface DiagramBox {
  key: string;
  number: number;
  name: string;
  owners: StageOwner[];
  x: number;
  y: number;
  width: number;
  height: number;
  sendsTo: string[];
  receivesFrom: string[];
}

export interface DiagramGate {
  x: number;
  y: number;
  label: string;
  labelY: number;
  labelWidth: number;
}

export interface DiagramArrow {
  from: number;
  to: number;
  y: number;
}

export interface ReworkLink {
  id: string;
  from: string;
  to: string;
  out: { x: number; y: number };
  into: { x: number; y: number };
}

export interface ReworkRoute {
  id: string;
  from: string;
  to: string;
  path: string;
}

export interface DiagramLayout {
  width: number;
  height: number;
  fullHeight: number;
  trackBottom: number;
  boxes: DiagramBox[];
  gates: DiagramGate[];
  arrows: DiagramArrow[];
  links: ReworkLink[];
  done: { x: number; y: number; width: number; height: number };
  summary: string;
}

export function stageOwners(stage: StageDefinition, ownerOf: (role: string) => string): StageOwner[] {
  if (stage.ownerRole) return [{ agent: ownerOf(stage.ownerRole), area: null }];
  return Object.entries(stage.assignments).map(([area, role]) => ({ agent: ownerOf(role), area: humanize(area) }));
}

function cardHeight(owners: StageOwner[]): number {
  const lines = owners.length === 0 ? OWNER_LINE : owners.reduce((sum, owner) => sum + OWNER_LINE + (owner.area ? AREA_LINE : 0), 0);
  return CARD_PAD + CARD_HEAD + OWNERS_GAP + lines + CARD_PAD;
}

function spread(n: number, start: number, end: number): number[] {
  if (n === 0) return [];
  const step = n === 1 ? 0 : Math.min(PORT_STEP, (end - start) / (n - 1));
  const first = (start + end) / 2 - (step * (n - 1)) / 2;
  return Array.from({ length: n }, (_, at) => first + at * step);
}

function reworkLinks(stages: StageDefinition[], boxes: DiagramBox[]): ReworkLink[] {
  const index = new Map(stages.map((stage, at) => [stage.key, at]));
  const pairs = stages.flatMap((stage, from) =>
    [...new Set(stage.reworkTargets)]
      .map((key) => index.get(key))
      .filter((to): to is number => to !== undefined && to < from)
      .map((to) => ({ from, to })),
  );
  const exits = new Map<string, number>();
  const entries = new Map<string, number>();
  boxes.forEach((box, at) => {
    const half = box.width / 2;
    const leaving = pairs.filter((pair) => pair.from === at).sort((a, b) => b.to - a.to);
    spread(leaving.length, box.x + PORT_INSET, box.x + half - 6).forEach((x, rank) => exits.set(`${String(at)}>${String(leaving[rank]?.to)}`, x));
    const arriving = pairs.filter((pair) => pair.to === at).sort((a, b) => b.from - a.from);
    spread(arriving.length, box.x + half + 6, box.x + box.width - PORT_INSET).forEach((x, rank) => entries.set(`${String(arriving[rank]?.from)}>${String(at)}`, x));
  });
  return pairs.map(({ from, to }) => {
    const source = boxes[from] as DiagramBox;
    const target = boxes[to] as DiagramBox;
    const id = `${String(from)}>${String(to)}`;
    return {
      id: `${source.key}->${target.key}`,
      from: source.key,
      to: target.key,
      out: { x: exits.get(id) ?? source.x, y: source.y + source.height },
      into: { x: entries.get(id) ?? target.x, y: target.y + target.height },
    };
  });
}

function lanes(links: ReworkLink[]): Map<string, number> {
  const placed: { link: ReworkLink; lane: number }[] = [];
  const width = (link: ReworkLink) => link.out.x - link.into.x;
  [...links].sort((a, b) => width(a) - width(b)).forEach((link) => {
    const inside = placed.filter((other) => other.link.into.x >= link.into.x && other.link.out.x <= link.out.x);
    let lane = 1 + Math.max(0, ...inside.map((other) => other.lane));
    const overlaps = (other: { link: ReworkLink; lane: number }) => other.lane === lane && other.link.into.x < link.out.x && link.into.x < other.link.out.x;
    while (placed.some(overlaps)) lane += 1;
    placed.push({ link, lane });
  });
  return new Map(placed.map(({ link, lane }) => [link.id, lane]));
}

function laneY(trackBottom: number, lane: number): number {
  return trackBottom + LANE_BASE + (lane - 1) * LANE_STEP;
}

export function routeReworks(links: ReworkLink[], trackBottom: number): { routes: ReworkRoute[]; bottom: number } {
  const lane = lanes(links);
  const n = (value: number) => String(Math.round(value * 10) / 10);
  const routes = links.map((link) => {
    const y = laneY(trackBottom, lane.get(link.id) ?? 1);
    const { out, into } = link;
    const path = `M ${n(out.x)} ${n(out.y)} V ${n(y - CORNER)} Q ${n(out.x)} ${n(y)} ${n(out.x - CORNER)} ${n(y)} H ${n(into.x + CORNER)} Q ${n(into.x)} ${n(y)} ${n(into.x)} ${n(y - CORNER)} V ${n(into.y + 2)}`;
    return { id: link.id, from: link.from, to: link.to, path };
  });
  const deepest = Math.max(0, ...lane.values());
  return { routes, bottom: deepest === 0 ? trackBottom : laneY(trackBottom, deepest) };
}

export function linksFor(links: ReworkLink[], key: string): ReworkLink[] {
  return links.filter((link) => link.from === key || link.to === key);
}

function describe(stages: StageDefinition[]): string {
  const steps = stages.flatMap((stage) => [stage.name, ...(stage.gateAfter ? [`operator approval ${humanize(stage.gateAfter)}`] : [])]);
  return `${steps.join(", then ")}, then operator confirms completion, then Done.`;
}

export function layoutFlow(stages: StageDefinition[], ownerOf: (role: string) => string): DiagramLayout {
  const owners = stages.map((stage) => stageOwners(stage, ownerOf));
  const heights = owners.map(cardHeight);
  const tallest = Math.max(DONE_HEIGHT, ...heights);
  const last = stages.length - 1;
  const gateLabel = (stage: StageDefinition, at: number) => {
    if (at < last) return stage.gateAfter ? humanize(stage.gateAfter) : null;
    return stage.gateAfter ? `${humanize(stage.gateAfter)} and completion` : "Operator confirms";
  };
  const labels = stages.map((stage, at) => gateLabel(stage, at));
  const hasGate = labels.some((label) => label !== null);
  const midY = TOP + tallest / 2;
  const trackBottom = Math.max(midY + tallest / 2, hasGate ? midY + GATE_LABEL_OFFSET + GATE_LABEL_HEIGHT : 0);

  const boxes: DiagramBox[] = [];
  const gates: DiagramGate[] = [];
  const arrows: DiagramArrow[] = [];
  let x = MARGIN;
  stages.forEach((stage, at) => {
    const height = heights[at] ?? tallest;
    boxes.push({
      key: stage.key,
      number: stage.number,
      name: stage.name,
      owners: owners[at] ?? [],
      x,
      y: midY - height / 2,
      width: CARD_WIDTH,
      height,
      sendsTo: [],
      receivesFrom: [],
    });
    x += CARD_WIDTH;
    const label = labels[at];
    const gap = label ? GATE_GAP : GAP;
    arrows.push({ from: x, to: x + gap, y: midY });
    if (label) gates.push({ x: x + gap / 2, y: midY, label, labelY: midY + GATE_LABEL_OFFSET, labelWidth: gap - 8 });
    x += gap;
  });
  const done = { x, y: midY - DONE_HEIGHT / 2, width: DONE_WIDTH, height: DONE_HEIGHT };

  const links = reworkLinks(stages, boxes);
  const byKey = new Map(boxes.map((box) => [box.key, box]));
  links.forEach((link) => {
    byKey.get(link.from)?.sendsTo.push(link.to);
    byKey.get(link.to)?.receivesFrom.push(link.from);
  });
  const order = new Map(boxes.map((box, at) => [box.key, at]));
  const byOrder = (a: string, b: string) => (order.get(a) ?? 0) - (order.get(b) ?? 0);
  boxes.forEach((box) => { box.sendsTo.sort(byOrder); box.receivesFrom.sort(byOrder); });

  const bottomOf = (subset: ReworkLink[]) => routeReworks(subset, trackBottom).bottom;
  const single = Math.max(trackBottom, ...boxes.map((box) => bottomOf(linksFor(links, box.key))));
  return {
    width: x + DONE_WIDTH + MARGIN,
    height: single + FOOT,
    fullHeight: Math.max(single, bottomOf(links)) + FOOT,
    trackBottom,
    boxes,
    gates,
    arrows,
    links,
    done,
    summary: describe(stages),
  };
}
