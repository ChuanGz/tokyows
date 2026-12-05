import { useId, useState } from "react";
import type { ReactNode } from "react";
import type { StageDefinition } from "../../../engine-client/types";
import { Button } from "../../../ui/controls";
import { layoutFlow, linksFor, routeReworks } from "../state/flowDiagram";
import type { DiagramBox, DiagramGate, DiagramLayout } from "../state/flowDiagram";
import "../flow.css";

const n = String;

function list(names: string[]): string {
  if (names.length <= 1) return names.join("");
  return `${names.slice(0, -1).join(", ")} or ${names.at(-1) ?? ""}`;
}

function stageLabel(box: DiagramBox, nameOf: (key: string) => string): string {
  const owners = box.owners.length === 0 ? "no owner" : box.owners.map((owner) => (owner.area ? `${owner.agent} (${owner.area})` : owner.agent)).join(", ");
  const sends = box.sendsTo.length === 0 ? "" : ` Can send work back to ${list(box.sendsTo.map(nameOf))}.`;
  return `Stage ${n(box.number)}, ${box.name}. Owner: ${owners}.${sends}`;
}

interface StageProps {
  box: DiagramBox;
  state: string;
  selected: boolean;
  label: string;
  onHover: (key: string | null) => void;
  onSelect: (key: string) => void;
}

function Stage({ box, state, selected, label, onHover, onSelect }: StageProps) {
  const sends = box.sendsTo.length;
  return (
    <foreignObject x={box.x} y={box.y} width={box.width} height={box.height}>
      <button
        type="button"
        className={`fd-stage ${state}`}
        aria-pressed={selected}
        aria-label={label}
        onPointerEnter={() => { onHover(box.key); }}
        onPointerLeave={() => { onHover(null); }}
        onFocus={() => { onHover(box.key); }}
        onBlur={() => { onHover(null); }}
        onClick={() => { onSelect(box.key); }}
      >
        <span className="fd-stage-head">
          <span className="fd-num">{box.number}</span>
          <span className="fd-name" title={box.name}>{box.name}</span>
          {sends > 0 && <span className="fd-sends" title={`Can send work back to ${n(sends)} earlier ${sends === 1 ? "stage" : "stages"}`}>↩ {sends}</span>}
        </span>
        <span className="fd-owners">
          {box.owners.length === 0 && <span className="fd-agent fd-none">No owner</span>}
          {box.owners.map((owner) => (
            <span key={`${owner.area ?? ""}-${owner.agent}`} className="fd-owner">
              {owner.area && <span className="fd-area">{owner.area}</span>}
              <span className="fd-agent" title={owner.agent}>{owner.agent}</span>
            </span>
          ))}
        </span>
      </button>
    </foreignObject>
  );
}

function Gate({ gate, dim }: { gate: DiagramGate; dim: boolean }) {
  const { x, y } = gate;
  return (
    <g className={`fd-gate${dim ? " is-dim" : ""}`}>
      <title>{`Operator approval: ${gate.label}`}</title>
      <path className="fd-gate-shape" d={`M ${n(x)} ${n(y - 11)} L ${n(x + 11)} ${n(y)} L ${n(x)} ${n(y + 11)} L ${n(x - 11)} ${n(y)} z`} />
      <path className="fd-gate-check" d={`M ${n(x - 4.5)} ${n(y + 0.2)} L ${n(x - 1.3)} ${n(y + 3.4)} L ${n(x + 4.6)} ${n(y - 3.2)}`} />
      <foreignObject x={x - gate.labelWidth / 2} y={gate.labelY} width={gate.labelWidth} height={32}>
        <div className="fd-gate-label">{gate.label}</div>
      </foreignObject>
    </g>
  );
}

function Done({ done, dim }: { done: DiagramLayout["done"]; dim: boolean }) {
  const cy = done.y + done.height / 2;
  return (
    <g className={`fd-done${dim ? " is-dim" : ""}`}>
      <rect className="fd-done-shape" x={done.x} y={done.y} width={done.width} height={done.height} rx={done.height / 2} />
      <path className="fd-done-check" d={`M ${n(done.x + 18)} ${n(cy)} l 3.5 3.5 l 6.5 -7`} />
      <text className="fd-done-text" x={done.x + 52} y={cy + 4.5} textAnchor="middle">Done</text>
    </g>
  );
}

function Caption({ layout, focus, showAll }: { layout: DiagramLayout; focus: DiagramBox | undefined; showAll: boolean }) {
  const nameOf = (key: string) => layout.boxes.find((box) => box.key === key)?.name ?? key;
  let content: ReactNode;
  if (focus) {
    const sends = focus.sendsTo.length > 0 ? <> can send work back to <strong>{list(focus.sendsTo.map(nameOf))}</strong>.</> : <> does not send work back.</>;
    const receives = focus.receivesFrom.length > 0 ? <> Can receive rework from {list(focus.receivesFrom.map(nameOf))}.</> : null;
    content = <><strong>{focus.name}</strong>{sends}{receives}</>;
  } else if (layout.links.length === 0) {
    content = "No stage in this flow can send work back.";
  } else if (showAll) {
    content = `Showing all ${n(layout.links.length)} rework paths. Hover or select a stage to trace its own.`;
  } else {
    content = "Hover or select a stage to see where it can send work back.";
  }
  return <p className="fd-caption" aria-live="polite">{content}</p>;
}

export function FlowDiagram({ stages, ownerOf }: { stages: StageDefinition[]; ownerOf: (role: string) => string }) {
  const marker = useId();
  const [hovered, setHovered] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [showAll, setShowAll] = useState(false);
  if (stages.length === 0) return null;

  const layout = layoutFlow(stages, ownerOf);
  const focusKey = hovered ?? selected;
  const focus = layout.boxes.find((box) => box.key === focusKey);
  const related = new Set(focus ? [...focus.sendsTo, ...focus.receivesFrom] : []);
  const visible = showAll ? layout.links : focus ? linksFor(layout.links, focus.key) : [];
  const { routes } = routeReworks(visible, layout.trackBottom);
  const touches = (route: { from: string; to: string }) => focus !== undefined && (route.from === focus.key || route.to === focus.key);
  const ordered = [...routes].sort((a, b) => Number(touches(a)) - Number(touches(b)));
  const height = showAll ? layout.fullHeight : layout.height;
  const nameOf = (key: string) => layout.boxes.find((box) => box.key === key)?.name ?? key;

  const stateOf = (box: DiagramBox) => {
    if (!focus) return "";
    if (box.key === focus.key) return "is-focus";
    return related.has(box.key) ? "is-related" : "is-dim";
  };

  return (
    <section
      className="flow-diagram"
      aria-label="Flow diagram"
      onKeyDown={(event) => { if (event.key === "Escape") setSelected(null); }}
    >
      <div className="fd-toolbar">
        <ul className="fd-legend">
          <li><span className="fd-key fd-key-stage" aria-hidden="true" />Stage</li>
          <li><span className="fd-key fd-key-gate" aria-hidden="true" />Operator approval</li>
          <li><span className="fd-key fd-key-back" aria-hidden="true" />Rework path</li>
        </ul>
        {layout.links.length > 0 && (
          <Button className="fd-toggle" aria-pressed={showAll} onClick={() => { setShowAll((value) => !value); }}>
            <span className="fd-key fd-key-back" aria-hidden="true" />
            {showAll ? "Hide rework paths" : "Show rework paths"}
          </Button>
        )}
      </div>
      <div className="fd-canvas">
        <svg
          viewBox={`0 0 ${n(layout.width)} ${n(height)}`}
          style={{ maxWidth: layout.width, minWidth: Math.round(layout.width * 0.8) }}
          role="group"
          aria-label={layout.summary}
        >
          <defs>
            <marker id={`${marker}-next`} viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto">
              <path className="fd-head" d="M 1 1 L 9 5 L 1 9" />
            </marker>
            <marker id={`${marker}-back`} viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto">
              <path className="fd-head-back" d="M 0 0 L 10 5 L 0 10 z" />
            </marker>
            <marker id={`${marker}-start`} viewBox="0 0 10 10" refX="5" refY="5" markerWidth="4" markerHeight="4">
              <circle className="fd-head-back" cx="5" cy="5" r="5" />
            </marker>
          </defs>
          {layout.arrows.map((arrow) => (
            <line key={arrow.from} className="fd-arrow" x1={arrow.from + 2} y1={arrow.y} x2={arrow.to - 3} y2={arrow.y} markerEnd={`url(#${marker}-next)`} />
          ))}
          {ordered.map((route) => (
            <path
              key={route.id}
              className={`fd-rework${focus && !touches(route) ? " is-muted" : ""}`}
              d={route.path}
              markerStart={`url(#${marker}-start)`}
              markerEnd={`url(#${marker}-back)`}
            >
              <title>{`${nameOf(route.from)} can send work back to ${nameOf(route.to)}`}</title>
            </path>
          ))}
          {layout.gates.map((gate) => <Gate key={gate.x} gate={gate} dim={focus !== undefined} />)}
          <Done done={layout.done} dim={focus !== undefined} />
          {layout.boxes.map((box) => (
            <Stage
              key={box.key}
              box={box}
              state={stateOf(box)}
              selected={selected === box.key}
              label={stageLabel(box, nameOf)}
              onHover={setHovered}
              onSelect={(key) => { setSelected((current) => (current === key ? null : key)); }}
            />
          ))}
        </svg>
      </div>
      <Caption layout={layout} focus={focus} showAll={showAll} />
    </section>
  );
}
